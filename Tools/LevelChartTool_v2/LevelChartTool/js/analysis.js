/*
 * Charge & Smash — Beat analysis
 * Pure functions, no DOM. Works in the browser (window.CSAnalysis) and in Node (module.exports).
 *
 * Pipeline:
 *   mono samples -> STFT (log-compressed magnitude) -> spectral flux onset envelopes
 *   -> tempo (autocorrelation + comb, octave prior) -> fine BPM + phase (beat grid fit)
 *   -> downbeat (bar phase) -> per-beat features (accent, bass, loudness, intensity)
 */
(function (root) {
  'use strict';

  const TARGET_SR = 22050;
  const FFT_SIZE = 1024;
  const HOP = 256; // ~11.6 ms per frame at 22.05 kHz
  const PULSE_LOW_WEIGHT = 3;
  // Log-compressed spectral flux fires as soon as an attack touches the tail of the analysis
  // window, i.e. ~11 ms before the true attack (measured on synthetic click tracks).
  const ONSET_LAG_SEC = 0.011;
  // Tempo is folded into this "natural" range (the user can still halve/double with the buttons)
  const BPM_LO = 80, BPM_HI = 175;

  // ---------- helpers ----------
  function downsample(samples, sr) {
    const ratio = sr / TARGET_SR;
    if (Math.abs(ratio - 1) < 1e-6) return { data: samples, sr };
    const n = Math.floor(samples.length / ratio);
    const out = new Float32Array(n);
    // box filter + linear pick: good enough for onset analysis (< 11 kHz content)
    const w = Math.max(1, Math.round(ratio));
    for (let i = 0; i < n; i++) {
      const s = Math.floor(i * ratio);
      let acc = 0;
      for (let k = 0; k < w && s + k < samples.length; k++) acc += samples[s + k];
      out[i] = acc / w;
    }
    return { data: out, sr: TARGET_SR };
  }

  function makeFFT(n) {
    const levels = Math.log2(n) | 0;
    const rev = new Uint32Array(n);
    for (let i = 0; i < n; i++) {
      let r = 0;
      for (let b = 0; b < levels; b++) r |= ((i >> b) & 1) << (levels - 1 - b);
      rev[i] = r;
    }
    const cos = new Float64Array(n / 2), sin = new Float64Array(n / 2);
    for (let i = 0; i < n / 2; i++) {
      cos[i] = Math.cos((2 * Math.PI * i) / n);
      sin[i] = Math.sin((2 * Math.PI * i) / n);
    }
    return function fft(re, im) {
      for (let i = 0; i < n; i++) {
        const j = rev[i];
        if (j > i) {
          let t = re[i]; re[i] = re[j]; re[j] = t;
          t = im[i]; im[i] = im[j]; im[j] = t;
        }
      }
      for (let size = 2; size <= n; size <<= 1) {
        const half = size >> 1, step = n / size;
        for (let i = 0; i < n; i += size) {
          for (let j = 0, k = 0; j < half; j++, k += step) {
            const a = i + j, b = a + half;
            const tr = re[b] * cos[k] + im[b] * sin[k];
            const ti = -re[b] * sin[k] + im[b] * cos[k];
            re[b] = re[a] - tr; im[b] = im[a] - ti;
            re[a] += tr; im[a] += ti;
          }
        }
      }
    };
  }

  function movingAverage(x, radius) {
    const n = x.length, out = new Float32Array(n);
    let acc = 0, count = 0;
    for (let i = 0; i < Math.min(n, radius); i++) { acc += x[i]; count++; }
    for (let i = 0; i < n; i++) {
      const add = i + radius, rem = i - radius - 1;
      if (add < n) { acc += x[add]; count++; }
      if (rem >= 0) { acc -= x[rem]; count--; }
      out[i] = acc / count;
    }
    return out;
  }

  function normalizeOnset(flux, fps) {
    // remove slowly varying baseline, half-wave rectify, scale to unit 95th percentile
    const base = movingAverage(flux, Math.round(fps * 0.25));
    const out = new Float32Array(flux.length);
    for (let i = 0; i < flux.length; i++) out[i] = Math.max(0, flux[i] - base[i]);
    const p = percentile(out, 0.95) || 1;
    for (let i = 0; i < out.length; i++) out[i] = Math.min(out[i] / p, 3);
    return out;
  }

  function percentile(arr, q) {
    const a = Array.from(arr).sort((x, y) => x - y);
    if (!a.length) return 0;
    return a[Math.min(a.length - 1, Math.max(0, Math.floor(q * (a.length - 1))))];
  }

  function median(arr) { return percentile(arr, 0.5); }

  // linear interpolation of an envelope at fractional frame
  function sampleEnv(env, f) {
    if (f < 0 || f >= env.length - 1) return 0;
    const i = Math.floor(f), t = f - i;
    return env[i] * (1 - t) + env[i + 1] * t;
  }

  // max of envelope in a small window around a time (seconds)
  function peakNear(env, fps, timeSec, winSec) {
    const c = timeSec * fps, r = Math.max(1, Math.round(winSec * fps));
    let m = 0;
    for (let i = Math.round(c) - r; i <= Math.round(c) + r; i++) {
      if (i >= 0 && i < env.length && env[i] > m) m = env[i];
    }
    return m;
  }

  // ---------- stage 1: onset envelopes ----------
  function computeEnvelopes(samples, sampleRate, onProgress) {
    const ds = downsample(samples, sampleRate);
    // pad half a window in front so that frame f is centred on time f / fps
    // (otherwise every onset is reported ~25 ms too early)
    const x = new Float32Array(ds.data.length + FFT_SIZE / 2);
    x.set(ds.data, FFT_SIZE / 2);
    const sr = ds.sr;
    const fps = sr / HOP;
    const frames = Math.max(1, Math.floor((x.length - FFT_SIZE) / HOP) + 1);
    const fft = makeFFT(FFT_SIZE);
    const win = new Float64Array(FFT_SIZE);
    for (let i = 0; i < FFT_SIZE; i++) win[i] = 0.5 - 0.5 * Math.cos((2 * Math.PI * i) / FFT_SIZE);

    const bins = FFT_SIZE / 2;
    const hzPerBin = sr / FFT_SIZE;
    const lowMax = Math.round(160 / hzPerBin);     // kick / bass
    const midMax = Math.round(2500 / hzPerBin);    // snare body, vocals, chords

    const fluxAll = new Float32Array(frames);
    const fluxLow = new Float32Array(frames);
    const fluxHigh = new Float32Array(frames);
    const rms = new Float32Array(frames);
    const centroid = new Float32Array(frames);
    const re = new Float64Array(FFT_SIZE), im = new Float64Array(FFT_SIZE);
    let prev = new Float32Array(bins), cur = new Float32Array(bins);

    for (let f = 0; f < frames; f++) {
      const off = f * HOP;
      let e = 0;
      for (let i = 0; i < FFT_SIZE; i++) {
        const s = x[off + i] || 0;
        e += s * s;
        re[i] = s * win[i];
        im[i] = 0;
      }
      rms[f] = Math.sqrt(e / FFT_SIZE);
      fft(re, im);
      let fa = 0, fl = 0, fh = 0, cw = 0, cs = 0;
      for (let k = 1; k < bins; k++) {
        const mag = Math.sqrt(re[k] * re[k] + im[k] * im[k]);
        const v = Math.log1p(100 * mag);
        cur[k] = v;
        const d = v - prev[k];
        if (d > 0) {
          fa += d;
          if (k <= lowMax) fl += d; else if (k > midMax) fh += d;
        }
        cw += mag * k; cs += mag;
      }
      fluxAll[f] = fa; fluxLow[f] = fl; fluxHigh[f] = fh;
      centroid[f] = cs > 0 ? (cw / cs) * hzPerBin : 0;
      const t = prev; prev = cur; cur = t;
      if (onProgress && (f & 1023) === 0) onProgress(f / frames);
    }
    fluxAll[0] = fluxLow[0] = fluxHigh[0] = 0;

    const onset = normalizeOnset(fluxAll, fps);
    const low = normalizeOnset(fluxLow, fps);
    // "pulse" = what the ear hears as the beat: bass/kick counts extra, so that hi-hats on the
    // off-beat don't fool the tempo / phase estimation
    const pulse = new Float32Array(frames);
    for (let i = 0; i < frames; i++) pulse[i] = onset[i] + PULSE_LOW_WEIGHT * low[i];
    return {
      fps,
      frames,
      duration: samples.length / sampleRate,
      onset,
      pulse,
      low,
      high: normalizeOnset(fluxHigh, fps),
      rms,
      centroid,
    };
  }

  // ---------- stage 2: tempo ----------
  function tempoCandidates(env, fps, minBpm, maxBpm) {
    minBpm = minBpm || 55; maxBpm = maxBpm || 210;
    const n = env.length;
    let mean = 0;
    for (let i = 0; i < n; i++) mean += env[i];
    mean /= n;
    const z = new Float32Array(n);
    for (let i = 0; i < n; i++) z[i] = env[i] - mean;

    const maxLag = Math.ceil((fps * 60) / (minBpm / 2)) + 2; // allow comb at 2x lag
    const acf = new Float64Array(maxLag + 1);
    for (let lag = 1; lag <= maxLag; lag++) {
      let s = 0;
      for (let i = 0; i + lag < n; i++) s += z[i] * z[i + lag];
      acf[lag] = s / (n - lag);
    }
    const acfAt = (lag) => {
      if (lag < 1 || lag >= maxLag) return 0;
      const i = Math.floor(lag), t = lag - i;
      return acf[i] * (1 - t) + acf[i + 1] * t;
    };

    const scores = [];
    for (let bpm = minBpm; bpm <= maxBpm + 1e-9; bpm += 0.25) {
      const L = (fps * 60) / bpm;
      // comb: beat period, 2 beats, 4 beats (bar), half beat (8th notes)
      const s = acfAt(L) + 0.5 * acfAt(2 * L) + 0.25 * acfAt(4 * L) + 0.25 * acfAt(L / 2);
      // mild octave prior centred on ~110 BPM (perceived tempo of most pop music)
      const prior = Math.exp(-0.5 * Math.pow(Math.log2(bpm / 110) / 1.0, 2));
      scores.push({ bpm, raw: s, score: s * (0.6 + 0.4 * prior) });
    }
    // local maxima
    const peaks = [];
    for (let i = 1; i < scores.length - 1; i++) {
      if (scores[i].score > scores[i - 1].score && scores[i].score >= scores[i + 1].score && scores[i].score > 0)
        peaks.push(scores[i]);
    }
    peaks.sort((a, b) => b.score - a.score);
    // de-duplicate peaks closer than 2 BPM
    const out = [];
    for (const p of peaks) {
      if (out.every((q) => Math.abs(q.bpm - p.bpm) > 2)) out.push(p);
      if (out.length >= 6) break;
    }
    const top = out.length ? out[0].score : 1;
    return out.map((p) => ({ bpm: p.bpm, strength: p.score / top }));
  }

  // Score a constant beat grid: mean onset at predicted beats (with tiny tolerance)
  function gridScore(env, fps, bpm, phaseSec, duration) {
    const period = 60 / bpm;
    let s = 0, c = 0;
    for (let t = phaseSec; t < duration; t += period) {
      const f = t * fps;
      s += Math.max(sampleEnv(env, f), sampleEnv(env, f - 1) * 0.8, sampleEnv(env, f + 1) * 0.8);
      c++;
    }
    return c ? s / c : 0;
  }

  // Fourier component of the onset envelope at the beat frequency gives coherence + phase
  function beatPhasor(env, fps, bpm) {
    const w = (2 * Math.PI * bpm) / 60 / fps;
    let re = 0, im = 0, tot = 0;
    for (let i = 0; i < env.length; i++) {
      re += env[i] * Math.cos(w * i);
      im += env[i] * Math.sin(w * i);
      tot += env[i];
    }
    const mag = Math.sqrt(re * re + im * im) / (tot || 1);
    let phase = Math.atan2(im, re); // peak of cosine at frame i where w*i = phase
    if (phase < 0) phase += 2 * Math.PI;
    const phaseSec = phase / ((2 * Math.PI * bpm) / 60);
    return { mag, phaseSec };
  }

  function refineTempo(env, fps, bpmGuess, duration) {
    // 1) fine sweep with the phasor (sharp peak for constant-tempo produced music)
    let best = { bpm: bpmGuess, mag: -1, phaseSec: 0 };
    for (let bpm = bpmGuess - 1.5; bpm <= bpmGuess + 1.5; bpm += 0.01) {
      const p = beatPhasor(env, fps, bpm);
      if (p.mag > best.mag) best = { bpm, mag: p.mag, phaseSec: p.phaseSec };
    }
    // 1b) produced music is usually at an integer (or .5) BPM: prefer it when its beat grid fits as well
    const fitPhase = (bpm) => {
      const period = 60 / bpm;
      let bp = 0, bs = -1;
      for (let ph = 0; ph < period; ph += 0.001) {
        const sc = gridScore(env, fps, bpm, ph, duration);
        if (sc > bs) { bs = sc; bp = ph; }
      }
      return { phase: bp, score: bs };
    };
    let fit = fitPhase(best.bpm);
    for (const snap of [1, 0.5]) {
      const r = Math.round(best.bpm / snap) * snap;
      if (Math.abs(r - best.bpm) < 0.6 && r !== best.bpm) {
        const f2 = fitPhase(r);
        if (f2.score >= fit.score * 0.97) { best = { bpm: r, mag: beatPhasor(env, fps, r).mag, phaseSec: 0 }; fit = f2; break; }
      }
    }
    const period = 60 / best.bpm;
    const bestPhase = (fit.phase + ONSET_LAG_SEC) % period, bestS = fit.score;
    return { bpm: best.bpm, coherence: best.mag, phaseSec: bestPhase, gridScore: bestS };
  }

  // The same pulse train fits at b, b/2 and 2b. Pick the octave that sits in the natural 80-175 BPM range;
  // if several do, prefer the one closest (in log scale) to ~125 BPM unless another is clearly stronger.
  function foldOctave(env, best) {
    const opts = [best.bpm / 2, best.bpm, best.bpm * 2].filter((b) => b >= BPM_LO && b <= BPM_HI);
    if (!opts.length || (opts.length === 1 && opts[0] === best.bpm)) return best;
    let pick = null, pickScore = -1;
    for (const b of opts) {
      const r = b === best.bpm ? best : Object.assign({}, refineTempo(env.pulse, env.fps, b, env.duration), { acfStrength: best.acfStrength });
      const prior = Math.exp(-0.5 * Math.pow(Math.log2(b / 125) / 0.6, 2));
      const sc = r.coherence * prior;
      if (sc > pickScore) { pickScore = sc; pick = r; }
    }
    return pick || best;
  }

  // The phasor peak is ~1.5 BPM wide on a 40 s clip, so finish with a direct search on the beat-grid score
  // (+-1 BPM, 0.05 steps): this separates e.g. 109 from 110 BPM, which drift 0.2 s apart over a minute.
  function polishTempo(env, best) {
    const fps = env.fps, dur = env.duration, e = env.pulse;
    const phaseFit = (bpm, step) => {
      const period = 60 / bpm;
      let bp = 0, bs = -1;
      for (let ph = 0; ph < period; ph += step) {
        const sc = gridScore(e, fps, bpm, ph, dur);
        if (sc > bs) { bs = sc; bp = ph; }
      }
      return { phase: bp, score: bs };
    };
    let top = { bpm: best.bpm, score: -1 };
    for (let bpm = best.bpm - 1; bpm <= best.bpm + 1.0001; bpm += 0.05) {
      const sc = phaseFit(bpm, 0.004).score;
      // tiny preference for integer / half BPM (produced music) and for staying near the estimate
      const nice = Math.abs(bpm - Math.round(bpm * 2) / 2) < 0.026 ? 1.01 : 1;
      if (sc * nice > top.score) top = { bpm, score: sc * nice };
    }
    const fine = refineTempoAt(env, top.bpm);
    return Object.assign({}, best, fine);
  }
  function refineTempoAt(env, bpm) {
    const period = 60 / bpm;
    let bp = 0, bs = -1;
    for (let ph = 0; ph < period; ph += 0.001) {
      const sc = gridScore(env.pulse, env.fps, bpm, ph, env.duration);
      if (sc > bs) { bs = sc; bp = ph; }
    }
    return { bpm: Math.round(bpm * 100) / 100, phaseSec: (bp + ONSET_LAG_SEC) % period, gridScore: bs, coherence: beatPhasor(env.pulse, env.fps, bpm).mag };
  }

  // How well does a constant grid hold across the song? (ms deviation per 16-beat window)
  function tempoStability(env, fps, bpm, phaseSec, duration) {
    const period = 60 / bpm;
    const winBeats = 16;
    const devs = [];
    for (let start = phaseSec; start + winBeats * period < duration; start += winBeats * period) {
      let bestD = 0, bestS = -1;
      for (let d = -0.08; d <= 0.08; d += 0.002) {
        let s = 0;
        for (let k = 0; k < winBeats; k++) s += sampleEnv(env, (start + k * period + d) * fps);
        if (s > bestS) { bestS = s; bestD = d; }
      }
      if (bestS > winBeats * 0.15) devs.push({ timeSec: start, devMs: bestD * 1000 });
    }
    const abs = devs.map((d) => Math.abs(d.devMs));
    return { windows: devs, medianAbsMs: median(abs), maxAbsMs: abs.length ? Math.max.apply(null, abs) : 0 };
  }

  // ---------- stage 3: per-beat features ----------
  function beatFeatures(env, bpm, phaseSec, beatsPerBar) {
    const period = 60 / bpm;
    const fps = env.fps;
    const nBeats = Math.floor((env.duration - phaseSec) / period) + 1;
    const beats = [];
    for (let b = 0; b < nBeats; b++) {
      const t = phaseSec + b * period;
      const f0 = Math.max(0, Math.floor((t - period / 2) * fps));
      const f1 = Math.min(env.frames - 1, Math.floor((t + period / 2) * fps));
      let e = 0, c = 0, cen = 0;
      for (let f = f0; f <= f1; f++) { e += env.rms[f] * env.rms[f]; cen += env.centroid[f]; c++; }
      beats.push({
        index: b,
        time: t,
        onset: peakNear(env.onset, fps, t, 0.035),
        low: peakNear(env.low, fps, t, 0.035),
        high: peakNear(env.high, fps, t, 0.035),
        offOnset: peakNear(env.onset, fps, t + period / 2, 0.035), // the "and" between beats
        loud: c ? Math.sqrt(e / c) : 0,
        centroid: c ? cen / c : 0,
      });
    }
    // loudness in dB, normalised to 0..1 over the song (5th..98th percentile)
    const db = beats.map((x) => 20 * Math.log10(x.loud + 1e-6));
    const lo = percentile(db, 0.05), hi = percentile(db, 0.98);
    beats.forEach((x, i) => { x.loudN = Math.max(0, Math.min(1, (db[i] - lo) / Math.max(1e-6, hi - lo))); });
    // intensity = smoothed loudness + rhythmic density over ~2 bars
    const raw = beats.map((x) => 0.7 * x.loudN + 0.3 * Math.min(1, (x.onset + x.offOnset) / 2));
    const sm = movingAverage(Float32Array.from(raw), beatsPerBar * 2);
    const sLo = percentile(sm, 0.03), sHi = percentile(sm, 0.97);
    beats.forEach((x, i) => { x.intensity = Math.max(0, Math.min(1, (sm[i] - sLo) / Math.max(1e-6, sHi - sLo))); });
    return beats;
  }

  // Which beat (mod beatsPerBar) is the downbeat? Kick + harmonic/loudness change at bar start.
  function detectDownbeat(beats, beatsPerBar) {
    const scores = new Array(beatsPerBar).fill(0);
    for (let p = 0; p < beatsPerBar; p++) {
      let s = 0, c = 0;
      for (let b = p; b < beats.length; b += beatsPerBar) {
        const prev = beats[b - 1];
        const change = prev ? Math.abs(beats[b].centroid - prev.centroid) / 1000 : 0;
        s += beats[b].low * 1.0 + beats[b].onset * 0.5 + Math.min(1, change) * 0.5;
        c++;
      }
      scores[p] = c ? s / c : 0;
    }
    let best = 0;
    for (let p = 1; p < beatsPerBar; p++) if (scores[p] > scores[best]) best = p;
    const sorted = scores.slice().sort((a, b) => b - a);
    return { phase: best, scores, confidence: sorted[1] > 0 ? sorted[0] / sorted[1] - 1 : 1 };
  }

  // ---------- public entry ----------
  /**
   * analyze(samples: Float32Array mono, sampleRate, options?) -> analysis object
   * options: { minBpm, maxBpm, beatsPerBar, onProgress(stage, fraction) }
   */
  function analyze(samples, sampleRate, options) {
    options = options || {};
    const beatsPerBar = options.beatsPerBar || 4;
    const progress = options.onProgress || function () {};
    progress('envelope', 0);
    const env = computeEnvelopes(samples, sampleRate, (f) => progress('envelope', f));
    progress('tempo', 0);
    const cands = tempoCandidates(env.pulse, env.fps, options.minBpm, options.maxBpm);
    if (!cands.length) throw new Error('Không tìm thấy nhịp trong file nhạc.');

    // refine top few; choose by grid fit (mixed with the octave-aware ACF strength)
    const refined = cands.slice(0, 4).map((c) => {
      const r = refineTempo(env.pulse, env.fps, c.bpm, env.duration);
      return Object.assign({}, r, { acfStrength: c.strength });
    });
    refined.forEach((r) => { r.confidence = r.coherence * (0.5 + 0.5 * r.acfStrength); });
    refined.sort((a, b) => b.confidence - a.confidence);
    let best = refined[0];
    best = foldOctave(env, best);
    best = polishTempo(env, best);
    progress('tempo', 1);

    return finishAnalysis(env, best.bpm, best.phaseSec, beatsPerBar, {
      candidates: refined.map((r) => ({ bpm: round(r.bpm, 2), confidence: round(r.confidence, 3) })),
      coherence: best.coherence,
    });
  }

  /** Rebuild beat-level data for a user-chosen BPM / phase (manual override). */
  function finishAnalysis(env, bpm, phaseSec, beatsPerBar, extra) {
    beatsPerBar = beatsPerBar || 4;
    const period = 60 / bpm;
    // first beat = earliest grid point at/after 0 s
    phaseSec = ((phaseSec % period) + period) % period;
    const beats = beatFeatures(env, bpm, phaseSec, beatsPerBar);
    const down = detectDownbeat(beats, beatsPerBar);
    const stability = tempoStability(env.pulse, env.fps, bpm, phaseSec, env.duration);
    return Object.assign({
      env,
      bpm: round(bpm, 2),
      beatPeriod: period,
      firstBeatSec: phaseSec,
      beatsPerBar,
      downbeatPhase: down.phase,
      downbeatConfidence: down.confidence,
      beats,
      stability,
    }, extra || {});
  }

  function snapPhase(env, bpm) {
    // keep the user's BPM exactly, only fit phase
    const period = 60 / bpm;
    let bestPhase = 0, bestS = -1;
    for (let ph = 0; ph < period; ph += 0.001) {
      const s = gridScore(env.pulse, env.fps, bpm, ph, env.duration);
      if (s > bestS) { bestS = s; bestPhase = ph; }
    }
    return { phaseSec: (bestPhase + ONSET_LAG_SEC) % period, score: bestS };
  }

  function round(x, d) { const m = Math.pow(10, d); return Math.round(x * m) / m; }

  const api = { analyze, finishAnalysis, snapPhase, gridScore, peakNear, percentile, round };
  if (typeof module !== 'undefined' && module.exports) module.exports = api;
  else root.CSAnalysis = api;
})(typeof window !== 'undefined' ? window : globalThis);
