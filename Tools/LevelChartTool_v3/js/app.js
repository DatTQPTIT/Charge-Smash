/* Charge & Smash — Level Chart Tool UI */
(function () {
  'use strict';
  const A = window.CSAnalysis, C = window.CSChart;
  const $ = (id) => document.getElementById(id);
  const TYPE_ROWS = ['hard', 'medium', 'soft']; // top -> bottom in the timeline
  const DRAFT_KEY = 'cs-level-chart-draft-v1';
  const TOOL_NAME = 'Charge & Smash Level Chart Tool v2';
  // colours are read from CSS once (not every frame)
  const COL = {};
  ['soft', 'medium', 'hard'].forEach((k) => { COL[k] = getComputedStyle(document.documentElement).getPropertyValue('--' + k).trim(); });

  // ---------------- state ----------------
  const S = {
    ctx: null, buffer: null, mono: null, fileName: '', duration: 0, peaks: null,
    env: null, analysis: null, detected: null,
    bpm: 120, offsetMs: 0, downbeat: 0,
    notes: [], selected: null,
    undo: [], redo: [],
    mode: 'edit',
    playing: false, playStartCtx: 0, playStartSong: 0, pausedAt: 0, source: null, rate: 1,
    nextClickBeat: 0, nextTickIdx: 0,
    view: { pxPerBeat: 48, scrollBeat: -2, snap: 2 },
    taps: [],
    game: null,
    dirty: true,
    beatChecked: false, exported: false,
  };

  // ---------------- time helpers ----------------
  const beatSec = () => 60 / S.bpm;
  const beatToTime = (b) => S.offsetMs / 1000 + b * beatSec();
  const timeToBeat = (t) => (t - S.offsetMs / 1000) / beatSec();
  const num = (id, d) => { const v = parseFloat($(id).value); return isFinite(v) ? v : d; };
  const T0 = () => num('T0', 3);
  const fmtTime = (t) => {
    const s = Math.max(0, t), m = Math.floor(s / 60);
    return `${m}:${(s - m * 60).toFixed(3).padStart(6, '0')}`;
  };

  function songTime() {
    if (!S.playing) return S.pausedAt;
    return S.playStartSong + (S.ctx.currentTime - S.playStartCtx) * S.rate;
  }
  // what the player hears right now (compensated for output latency + user setting)
  function heardTime() {
    if (!S.playing) return S.pausedAt;
    const lat = (S.ctx.outputLatency || 0) + (S.ctx.baseLatency || 0) + num('latencyMs', 0) / 1000;
    return songTime() - lat * S.rate;
  }

  // ---------------- meta / level ----------------
  function readMeta() {
    return {
      levelId: $('levelId').value.trim() || 'level_xx',
      levelName: $('levelName').value.trim(),
      difficulty: $('difficulty').value,
      audioTrack: $('audioTrack').value.trim(),
      bpm: A.round(S.bpm, 3),
      offsetMs: Math.round(S.offsetMs),
      maxHearts: num('maxHearts', 3),
      travelTimeBeats: T0(),
      physicsConfig: {
        sourceVoltage: num('voltage', 5), resistance: num('resistance', 1000), capacitance: num('capacitance', 0.001),
        tau: num('tau', 1), overchargeMarginSec: num('overMargin', 0.35), overchargeLockBeats: num('overLock', 1.2),
      },
      scoringConfig: {
        baseScore: num('baseScore', 100), toleranceSec: num('tolerance', 0.1), minHitRatio: num('minHit', 0.7),
        comboBonus: num('comboBonus', 0.1), comboCap: num('comboCap', 2),
      },
    };
  }
  function currentLevel(withEditor) {
    const extra = withEditor ? {
      tool: TOOL_NAME,
      audioFile: S.fileName,
      audioDurationSec: A.round(S.duration, 3),
      beatsPerBar: 4,
      downbeatBeat: S.downbeat,
      detectedBpm: S.detected ? S.detected.bpm : null,
      generator: { density: num('density', 0.5), bufferBeats: num('buffer', 0.5), grid: num('genGrid', 1), seed: num('seed', 1) },
      exportedAt: new Date().toISOString(),
    } : null;
    return C.buildLevelJson(readMeta(), S.notes, extra);
  }

  // ---------------- undo ----------------
  function snapshot() {
    S.undo.push(JSON.stringify(S.notes));
    if (S.undo.length > 200) S.undo.shift();
    S.redo.length = 0;
  }
  function undo() {
    if (!S.undo.length) return;
    S.redo.push(JSON.stringify(S.notes));
    S.notes = JSON.parse(S.undo.pop());
    S.selected = null; changed();
  }
  function redo() {
    if (!S.redo.length) return;
    S.undo.push(JSON.stringify(S.notes));
    S.notes = JSON.parse(S.redo.pop());
    S.selected = null; changed();
  }

  // ---------------- audio ----------------
  function ensureCtx() {
    if (!S.ctx) S.ctx = new (window.AudioContext || window.webkitAudioContext)();
    if (S.ctx.state === 'suspended') S.ctx.resume();
    return S.ctx;
  }

  async function loadAudioFile(file) {
    showBusy('Đang giải mã âm thanh…');
    try {
      const ctx = ensureCtx();
      const buf = await ctx.decodeAudioData(await file.arrayBuffer());
      stop();
      S.buffer = buf; S.fileName = file.name; S.duration = buf.duration;
      const n = buf.length, mono = new Float32Array(n);
      for (let c = 0; c < buf.numberOfChannels; c++) {
        const d = buf.getChannelData(c);
        for (let i = 0; i < n; i++) mono[i] += d[i] / buf.numberOfChannels;
      }
      S.mono = mono;
      S.peaks = buildPeaks(mono, buf.sampleRate, 200);
      $('songName').textContent = `${file.name} · ${fmtTime(buf.duration)}`;
      showBusy('Đang dò nhịp (BPM, offset)…');
      await nextFrame();
      const an = A.analyze(mono, buf.sampleRate);
      S.env = an.env;
      S.detected = { bpm: an.bpm, offsetMs: an.firstBeatSec * 1000, candidates: an.candidates };

      let keepImported = S.notes.length > 0 && S.importedLevel;
      if (keepImported && S.importedAudioName && S.importedAudioName !== file.name) {
        hideBusy();
        keepImported = await ask(`Chart đang mở được làm cho "${S.importedAudioName}", còn file vừa mở là "${file.name}".\n\nGiữ chart cũ (cùng BPM / điểm bắt đầu nhịp cũ), hay dò nhịp mới và gợi ý chart mới?`, 'Giữ chart cũ', 'Dò nhịp mới');
        showBusy('Đang xử lý…');
      }
      S.exported = false;
      if (keepImported) {
        S.beatChecked = true;
        // keep the imported chart's timing, rebuild features for it
        applyTiming(S.bpm, S.offsetMs, false);
      } else {
        S.downbeat = an.downbeatPhase;
        S.beatChecked = false;
        applyTiming(an.bpm, an.firstBeatSec * 1000, false);
        S.downbeat = S.analysis.downbeatPhase;
        $('downbeat').value = String(S.downbeat);
        guessMetaFromFile(file.name);
        generate(false);
      }
      S.importedLevel = false;
      enableControls(true);
      S.pausedAt = 0;
      S.view.scrollBeat = -2;
      changed();
      saveDraft();
    } catch (err) {
      console.error(err);
      toast('Không mở được file nhạc: ' + err.message + '\nThử file .mp3 / .wav / .ogg khác.', 'err', 7000);
    } finally {
      hideBusy();
    }
  }

  function guessMetaFromFile(name) {
    const base = name.replace(/\.[^.]+$/, '');
    if (!$('levelName').dataset.touched) $('levelName').value = base;
  }

  function buildPeaks(mono, sr, perSec) {
    const step = Math.max(1, Math.floor(sr / perSec));
    const n = Math.ceil(mono.length / step);
    const mn = new Float32Array(n), mx = new Float32Array(n);
    for (let i = 0; i < n; i++) {
      let a = 1, b = -1;
      const end = Math.min(mono.length, (i + 1) * step);
      for (let j = i * step; j < end; j++) { const v = mono[j]; if (v < a) a = v; if (v > b) b = v; }
      mn[i] = a; mx[i] = b;
    }
    return { mn, mx, perSec: sr / step };
  }

  // bpm/offset changed -> rebuild per-beat features (no chart change unless asked)
  function applyTiming(bpm, offsetMs, shiftNotes) {
    const period = 60 / bpm;
    let off = offsetMs / 1000, beatShift = 0;
    while (off < 0) { off += period; beatShift -= 1; }
    while (off >= period) { off -= period; beatShift += 1; }
    if (shiftNotes && beatShift !== 0) {
      // keep notes at the same audio time when beat 0 jumps by one beat
      S.notes.forEach((n) => { n.hitBeat = A.round(n.hitBeat - beatShift, 3); });
    }
    S.bpm = bpm; S.offsetMs = off * 1000;
    if (S.env) {
      S.analysis = A.finishAnalysis(S.env, bpm, off, 4, {});
    }
    $('bpm').value = A.round(S.bpm, 2);
    $('offsetMs').value = Math.round(S.offsetMs);
    renderAnalysisInfo();
    if (S.playing) { S.nextClickBeat = Math.ceil(timeToBeat(songTime())); }
    changed();
  }

  function play(from) {
    if (!S.buffer) return;
    ensureCtx();
    stopSource();
    const t = Math.max(0, Math.min(from != null ? from : S.pausedAt, S.duration - 0.01));
    const src = S.ctx.createBufferSource();
    src.buffer = S.buffer;
    src.playbackRate.value = S.rate;
    src.connect(S.ctx.destination);
    const startAt = S.ctx.currentTime + 0.06;
    src.start(startAt, t);
    src.onended = () => { if (S.source === src) { S.playing = false; S.pausedAt = S.duration; S.source = null; updatePlayBtn(); } };
    S.source = src; S.playing = true; S.playStartCtx = startAt; S.playStartSong = t;
    S.nextClickBeat = Math.ceil(timeToBeat(t) - 1e-6);
    S.nextTickIdx = 0;
    resetGame(timeToBeat(t));
    updatePlayBtn();
  }
  function pause() {
    if (!S.playing) return;
    S.pausedAt = songTime();
    stopSource(); S.playing = false; updatePlayBtn();
  }
  function stop() { stopSource(); S.playing = false; S.pausedAt = 0; updatePlayBtn(); }
  function stopSource() {
    if (S.source) { try { S.source.onended = null; S.source.stop(); } catch (e) { /* already stopped */ } S.source = null; }
  }
  function togglePlay() { S.playing ? pause() : play(); }
  function seek(t) {
    const was = S.playing;
    S.pausedAt = Math.max(0, Math.min(S.duration, t));
    if (was) play(S.pausedAt); else { resetGame(timeToBeat(S.pausedAt)); S.dirty = true; }
  }
  function updatePlayBtn() { $('btnPlay').textContent = S.playing ? '⏸ Dừng' : '▶ Phát'; }

  function click(when, freq, vol, dur) {
    const ctx = S.ctx, o = ctx.createOscillator(), g = ctx.createGain();
    o.frequency.value = freq; o.type = 'square';
    g.gain.setValueAtTime(vol, when);
    g.gain.exponentialRampToValueAtTime(0.0001, when + dur);
    o.connect(g); g.connect(ctx.destination);
    o.start(when); o.stop(when + dur + 0.01);
  }
  const songToCtx = (t) => S.playStartCtx + (t - S.playStartSong) / S.rate;

  function scheduleClicks() {
    if (!S.playing) return;
    const horizon = songTime() + 0.2 * S.rate;
    if ($('metronome').checked) {
      while (beatToTime(S.nextClickBeat) < horizon) {
        const b = S.nextClickBeat++;
        const when = songToCtx(beatToTime(b));
        if (when < S.ctx.currentTime) continue;
        const isBar = ((b - S.downbeat) % 4 + 4) % 4 === 0;
        click(when, isBar ? 1500 : 1000, isBar ? 0.12 : 0.07, 0.03);
      }
    } else {
      S.nextClickBeat = Math.ceil(timeToBeat(horizon));
    }
    if ($('noteTicks').checked && S.mode === 'edit') {
      const now = songTime();
      while (S.nextTickIdx < S.notes.length && beatToTime(S.notes[S.nextTickIdx].hitBeat) < horizon) {
        const n = S.notes[S.nextTickIdx++];
        const t = beatToTime(n.hitBeat);
        if (t < now - 0.01) continue;
        click(songToCtx(t), n.type === 'hard' ? 180 : n.type === 'medium' ? 260 : 380, 0.18, 0.09);
      }
    }
  }

  // ---------------- analysis UI ----------------
  function renderAnalysisInfo() {
    const box = $('candidates');
    box.innerHTML = '';
    if (S.detected) {
      const list = [];
      S.detected.candidates.forEach((c) => list.push(c.bpm));
      [S.detected.bpm / 2, S.detected.bpm * 2].forEach((b) => { if (b >= 40 && b <= 260) list.push(A.round(b, 2)); });
      const uniq = [];
      list.forEach((b) => { if (uniq.every((u) => Math.abs(u - b) > 0.5)) uniq.push(b); });
      uniq.forEach((b) => {
        const el = document.createElement('button');
        el.className = 'chip' + (Math.abs(b - S.bpm) < 0.05 ? ' active' : '');
        el.textContent = b + ' BPM';
        el.title = 'Dùng BPM này và tự căn offset';
        el.onclick = () => setBpmFit(b);
        box.appendChild(el);
      });
    }
    const an = S.analysis;
    if (!an) { $('analysisInfo').textContent = ''; return; }
    const st = an.stability;
    const ok = st.medianAbsMs < 12;
    $('analysisInfo').innerHTML =
      `Beat 0 tại ${(S.offsetMs / 1000).toFixed(3)} s · 1 beat = ${(beatSec() * 1000).toFixed(0)} ms<br>` +
      (ok ? `✅ Nhịp đều (lệch trung vị ${st.medianAbsMs.toFixed(0)} ms)`
        : `⚠️ Nhịp có thể không đều (lệch ${st.medianAbsMs.toFixed(0)} ms, tối đa ${st.maxAbsMs.toFixed(0)} ms) — hãy nghe thử bằng tiếng click`) +
      (an.downbeatConfidence < 0.15 ? '<br>ℹ️ Phách 1 của ô nhịp: chưa chắc — chỉnh ở “Tuỳ chọn nghe” nếu vạch đậm không khớp nhạc.' : '');
  }

  function setBpmFit(bpm) {
    if (!S.env) return;
    const r = A.snapPhase(S.env, bpm);
    snapshot();
    const oldNotes = S.notes.map((n) => ({ n, t: beatToTime(n.hitBeat) }));
    applyTiming(bpm, r.phaseSec * 1000, false);
    // keep notes at their audio time, re-snapped to the new grid (¼ beat)
    oldNotes.forEach((o) => { o.n.hitBeat = Math.round(timeToBeat(o.t) * 4) / 4; });
    C.renumber(S.notes);
    changed();
  }

  // ---------------- generate ----------------
  function generate(withUndo) {
    if (!S.analysis) return;
    if (withUndo !== false) snapshot();
    const diff = $('difficulty').value;
    S.notes = C.suggest(S.analysis, {
      difficulty: diff,
      density: num('density', 0.5),
      travelTimeBeats: T0(),
      bufferBeats: num('buffer', C.PRESETS[diff].buffer),
      grid: num('genGrid', C.PRESETS[diff].grid),
      seed: num('seed', 1),
      downbeatPhase: S.downbeat,
    });
    S.selected = null;
    changed();
    if (withUndo !== false) {
      S.exported = false;
      if (S.notes.length) toast(`Đã gợi ý ${S.notes.length} nốt (${diff}). Chưa ưng: đổi “Số lượng nốt” rồi bấm lại, hoặc bấm 🎲.`, 'ok');
      else toast('Không tạo được nốt nào — hãy tăng “Số lượng nốt” hoặc kiểm tra lại nhịp.', 'warn');
    }
  }

  function applyPreset() {
    const diff = $('difficulty').value, p = C.PRESETS[diff];
    $('buffer').value = p.buffer;
    $('genGrid').value = String(p.grid);
    $('diffDesc').textContent = `Nốt cách nhau ${p.minGap}–${p.maxGap} beat · nghỉ tối thiểu ${p.buffer} beat` + (p.grid === 2 ? ' · có nốt ở nửa beat' : '');
  }

  // ---------------- validation / stats ----------------
  let lastIssues = [];
  function refreshChecks() {
    const lvl = currentLevel(false);
    lastIssues = C.validate(lvl, { bufferBeats: num('buffer', 0.5), audioDurationSec: S.duration || null });
    const ul = $('issues');
    ul.innerHTML = '';
    const errs = lastIssues.filter((i) => i.level === 'error').length;
    const warns = lastIssues.filter((i) => i.level === 'warn').length;
    const badge = $('issueCount');
    badge.textContent = errs ? `${errs} lỗi` : warns ? `${warns} cảnh báo` : '✔ OK';
    badge.className = 'badge ' + (errs ? 'err' : warns ? '' : 'ok');
    if (!errs && !warns && S.notes.length) {
      const li = document.createElement('li'); li.className = 'okline';
      li.textContent = '✅ Chart chơi được: nốt nào cũng đủ thời gian giữ và thả.';
      ul.appendChild(li);
    }
    const order = { error: 0, warn: 1, info: 2 };
    lastIssues.slice().sort((a, b) => order[a.level] - order[b.level]).slice(0, 200).forEach((i) => {
      const li = document.createElement('li');
      li.className = i.level;
      li.textContent = (i.level === 'error' ? '⛔ ' : i.level === 'warn' ? '⚠️ ' : 'ℹ️ ') + i.msg;
      if (i.noteId) { li.onclick = () => focusNote(i.noteId); li.title = 'Bấm để nhảy tới nốt này'; }
      ul.appendChild(li);
    });
    $('btnFix').hidden = !lastIssues.some((i) => i.noteId && (i.level === 'error' || i.level === 'warn'));
    const st = C.stats(lvl);
    $('stats').innerHTML = S.notes.length ? [
      `Số nốt: <b>${st.count}</b> (Mềm ${st.byType.soft} · TB ${st.byType.medium} · Cứng ${st.byType.hard})`,
      `Thời lượng chart: <b>${fmtTime(st.durationSec)}</b> · <b>${st.notesPerMinute.toFixed(1)}</b> nốt/phút`,
      `Khoảng cách: nhỏ nhất <b>${st.minGapBeats}</b> beat · trung bình <b>${st.avgGapBeats.toFixed(2)}</b> beat`,
      `Điểm tối đa (toàn Perfect): <b>${st.maxScore.toLocaleString('vi-VN')}</b>`,
    ].join('<br>') : '—';
    S.issueIds = new Map();
    lastIssues.forEach((i) => { if (i.noteId && (i.level === 'error' || i.level === 'warn')) {
      const prev = S.issueIds.get(i.noteId);
      if (prev !== 'error') S.issueIds.set(i.noteId, i.level);
    } });
    updateGuide();
  }

  function focusNote(id) {
    const n = S.notes.find((x) => x.id === id);
    if (!n) return;
    S.selected = n;
    S.dirty = true;
    const w = $('timeline').clientWidth;
    S.view.scrollBeat = n.hitBeat - (w / S.view.pxPerBeat) * 0.4;
    S.dirty = true;
  }

  function changed() {
    C.renumber(S.notes);
    refreshChecks();
    S.nextTickIdx = S.notes.findIndex((n) => beatToTime(n.hitBeat) >= songTime());
    if (S.nextTickIdx < 0) S.nextTickIdx = S.notes.length;
    S.dirty = true;
    saveDraftSoon();
  }

  // ---------------- timeline drawing ----------------
  const TL = { ruler: 22, waveTop: 24, waveH: 100, onsetTop: 128, onsetH: 34, laneTop: 168, laneH: 40 };
  function fitCanvas(cv) {
    const dpr = window.devicePixelRatio || 1;
    const w = cv.clientWidth, h = cv.clientHeight;
    if (cv.width !== Math.round(w * dpr) || cv.height !== Math.round(h * dpr)) {
      cv.width = Math.round(w * dpr); cv.height = Math.round(h * dpr);
    }
    const g = cv.getContext('2d');
    g.setTransform(dpr, 0, 0, dpr, 0, 0);
    return { g, w, h };
  }
  const bx = (b) => (b - S.view.scrollBeat) * S.view.pxPerBeat;
  const xb = (x) => x / S.view.pxPerBeat + S.view.scrollBeat;
  const laneY = (type) => TL.laneTop + TYPE_ROWS.indexOf(type) * TL.laneH;

  function drawTimeline() {
    const { g, w, h } = fitCanvas($('timeline'));
    g.clearRect(0, 0, w, h);
    const col = COL;
    const b0 = Math.floor(xb(0)), b1 = Math.ceil(xb(w));

    // intensity shading
    if (S.analysis) {
      for (let b = Math.max(0, b0); b <= b1 && b < S.analysis.beats.length; b++) {
        const it = S.analysis.beats[b].intensity;
        g.fillStyle = `rgba(79,179,255,${0.03 + it * 0.1})`;
        g.fillRect(bx(b - 0.5), TL.waveTop, S.view.pxPerBeat, TL.waveH);
      }
    }
    // waveform
    if (S.peaks) {
      const p = S.peaks, mid = TL.waveTop + TL.waveH / 2;
      g.fillStyle = '#5d7088';
      for (let x = 0; x < w; x++) {
        const t0 = beatToTime(xb(x)), t1 = beatToTime(xb(x + 1));
        const i0 = Math.max(0, Math.floor(t0 * p.perSec)), i1 = Math.min(p.mn.length, Math.ceil(t1 * p.perSec));
        if (i1 <= 0 || i0 >= p.mn.length) continue;
        let a = 0, c = 0;
        for (let i = i0; i < Math.max(i0 + 1, i1); i++) { if (p.mn[i] < a) a = p.mn[i]; if (p.mx[i] > c) c = p.mx[i]; }
        g.fillRect(x, mid - c * TL.waveH * 0.48, 1, Math.max(1, (c - a) * TL.waveH * 0.48));
      }
    }
    // onset envelope
    if (S.env) {
      g.strokeStyle = '#c792ea'; g.lineWidth = 1; g.beginPath();
      for (let x = 0; x < w; x += 1) {
        const f = beatToTime(xb(x)) * S.env.fps;
        const v = f >= 0 && f < S.env.onset.length ? S.env.onset[Math.floor(f)] : 0;
        const y = TL.onsetTop + TL.onsetH - Math.min(1, v / 2) * TL.onsetH;
        x === 0 ? g.moveTo(x, y) : g.lineTo(x, y);
      }
      g.stroke();
    }
    // lanes background
    TYPE_ROWS.forEach((t, i) => {
      g.fillStyle = i % 2 ? '#10141a' : '#131820';
      g.fillRect(0, TL.laneTop + i * TL.laneH, w, TL.laneH);
      g.fillStyle = '#5b6575'; g.font = '11px Segoe UI, sans-serif';
      g.fillText(C.TYPE_INFO[t].label, 4, TL.laneTop + i * TL.laneH + 12);
    });
    // beat grid
    const sub = S.view.snap;
    for (let k = Math.floor(b0 * sub); k <= b1 * sub; k++) {
      const b = k / sub, x = Math.round(bx(b)) + 0.5;
      const isBeat = k % sub === 0;
      const isBar = isBeat && ((b - S.downbeat) % 4 + 4) % 4 === 0;
      if (!isBeat && S.view.pxPerBeat / sub < 6) continue;
      g.strokeStyle = isBar ? '#4a5a70' : isBeat ? '#2a3442' : '#1b222c';
      g.beginPath(); g.moveTo(x, isBar ? 0 : TL.ruler); g.lineTo(x, h); g.stroke();
      if (isBar) {
        g.fillStyle = '#9fb0c6'; g.font = '11px Segoe UI, sans-serif';
        const bar = Math.floor((b - S.downbeat) / 4) + 1;
        g.fillText(`${bar}`, x + 3, 12);
      } else if (isBeat && S.view.pxPerBeat > 28) {
        g.fillStyle = '#5b6575'; g.font = '10px Segoe UI, sans-serif';
        g.fillText(String(b), x + 2, 19);
      }
    }
    g.fillStyle = '#5b6575'; g.font = '10px Segoe UI, sans-serif';
    g.fillText('số ô nhịp', w - 52, 12);

    // notes. For every note the timeline shows the real gameplay phases (left -> right):
    //   spawn --(Charge Circle shrinks, T2)--> press --(Charge Bar fills, T1)--> release = diamond = item under the hammer
    const T0b = T0();
    const tolB = num('tolerance', 0.1) / beatSec();
    const overB = num('overMargin', 0.35) / beatSec();
    const minB = num('minHit', 0.7);
    S.notes.forEach((n) => {
      const x = bx(n.hitBeat);
      const t1 = C.t1Of(n.type);
      const xs = bx(n.hitBeat - t1);
      const xsp = bx(n.hitBeat - T0b);
      if (x < -20 || xsp > w + 20) return;
      const y = laneY(n.type) + TL.laneH / 2;
      const issue = S.issueIds && S.issueIds.get(n.id);
      const c = col[n.type];
      // 1) Charge Circle phase: thin yellow line + ring that closes at the press moment
      g.strokeStyle = '#ffd25e99'; g.lineWidth = 2; g.setLineDash([3, 3]);
      g.beginPath(); g.moveTo(xsp, y); g.lineTo(xs, y); g.stroke(); g.setLineDash([]);
      g.beginPath(); g.arc(xsp, y, 4, 0, Math.PI * 2); g.stroke();               // item spawns
      g.beginPath(); g.arc(xs, y, 6, 0, Math.PI * 2); g.stroke(); g.lineWidth = 1; // circle closes = press here
      // 2) Charge Bar phase: coloured bar from press to hit; darker start = "minimum" threshold, green = Perfect window
      g.globalAlpha = 0.35; g.fillStyle = c;
      g.fillRect(xs, y - 7, x - xs, 14);
      g.globalAlpha = 0.55; g.fillRect(xs, y - 7, (x - xs) * minB, 14);          // below min = Weak
      g.globalAlpha = 1;
      g.fillStyle = '#7ddc55aa'; g.fillRect(x - tolB * S.view.pxPerBeat, y - 9, tolB * S.view.pxPerBeat * 2, 18); // release window ±tol
      g.fillStyle = '#ff5d5d'; g.fillRect(x + overB * S.view.pxPerBeat - 1, y - 9, 2, 18);                  // overcharge limit
      if (S.selected === n) {
        g.strokeStyle = '#ffffff55'; g.setLineDash([4, 4]);
        g.beginPath(); g.moveTo(xsp, TL.laneTop); g.lineTo(xsp, TL.laneTop + TL.laneH * 3); g.stroke();
        g.setLineDash([]);
        g.fillStyle = '#ffffffcc'; g.font = '10px Segoe UI, sans-serif';
        g.fillText('vật xuất hiện (vòng bắt đầu co)', xsp + 3, TL.laneTop + TL.laneH * 3 - 4);
        g.fillText('bấm giữ', xs - 14, y + 20);
      }
      g.save(); g.translate(x, y); g.rotate(Math.PI / 4);
      g.fillStyle = c; g.fillRect(-6, -6, 12, 12);
      if (issue || S.selected === n) {
        g.lineWidth = 2.5;
        g.strokeStyle = S.selected === n ? '#fff' : issue === 'error' ? '#ff3b3b' : '#ffb547';
        g.strokeRect(-7, -7, 14, 14);
      }
      g.restore();
      if (S.view.pxPerBeat > 30) {
        g.fillStyle = '#c7d0dc'; g.font = '10px Segoe UI, sans-serif';
        g.fillText('#' + n.id, x + 8, y - 8);
      }
    });

    // playhead
    const ph = bx(timeToBeat(heardTime()));
    if (ph >= 0 && ph <= w) {
      g.strokeStyle = '#ffd25e'; g.lineWidth = 2;
      g.beginPath(); g.moveTo(ph, 0); g.lineTo(ph, h); g.stroke(); g.lineWidth = 1;
    }
    // labels
    g.fillStyle = '#5b6575'; g.font = '10px Segoe UI, sans-serif';
    g.fillText('sóng âm · nền xanh đậm = đoạn nhạc to / mạnh', 4, TL.waveTop + 10);
    g.fillText('điểm nhấn của nhạc (trống, bass…) — nốt nên đặt gần các đỉnh này', 4, TL.onsetTop + 10);
  }

  function drawOverview() {
    const { g, w, h } = fitCanvas($('overview'));
    g.clearRect(0, 0, w, h);
    if (!S.peaks || !S.duration) return;
    const p = S.peaks, mid = h / 2;
    g.fillStyle = '#3d4b5e';
    for (let x = 0; x < w; x++) {
      const i0 = Math.floor((x / w) * p.mn.length), i1 = Math.floor(((x + 1) / w) * p.mn.length);
      let a = 0, c = 0;
      for (let i = i0; i < Math.max(i0 + 1, i1); i++) { if (p.mn[i] < a) a = p.mn[i]; if (p.mx[i] > c) c = p.mx[i]; }
      g.fillRect(x, mid - c * h * 0.45, 1, Math.max(1, (c - a) * h * 0.45));
    }
    S.notes.forEach((n) => {
      const x = (beatToTime(n.hitBeat) / S.duration) * w;
      g.fillStyle = COL[n.type];
      g.fillRect(x, h - 8, 2, 6);
    });
    const vw = $('timeline').clientWidth;
    const a = (beatToTime(S.view.scrollBeat) / S.duration) * w, b = (beatToTime(xb(vw)) / S.duration) * w;
    g.strokeStyle = '#4fb3ff'; g.strokeRect(a, 1, Math.max(2, b - a), h - 2);
    const ph = (heardTime() / S.duration) * w;
    g.fillStyle = '#ffd25e'; g.fillRect(ph, 0, 2, h);
  }

  // ---------------- timeline interaction ----------------
  let drag = null;
  function hitNote(x, y) {
    let best = null, bd = 1e9;
    S.notes.forEach((n) => {
      const ly = laneY(n.type);
      if (y < ly || y > ly + TL.laneH) return;
      const xh = bx(n.hitBeat), xs = bx(n.hitBeat - C.t1Of(n.type));
      const d = x >= xs - 4 && x <= xh + 9 ? Math.abs(x - xh) : 1e9;
      if (d < bd) { bd = d; best = n; }
    });
    return best;
  }
  function snapBeat(b) { return Math.round(b * S.view.snap) / S.view.snap; }

  function onTimelineDown(e) {
    const r = e.currentTarget.getBoundingClientRect();
    const x = e.clientX - r.left, y = e.clientY - r.top;
    if (y < TL.laneTop) { // ruler / waveform click = seek
      seek(beatToTime(xb(x)));
      drag = { kind: 'seek' };
      return;
    }
    const n = hitNote(x, y);
    if (e.button === 2) { if (n) { snapshot(); S.notes.splice(S.notes.indexOf(n), 1); S.selected = null; changed(); } return; }
    if (n) {
      S.selected = n;
      drag = { kind: 'note', note: n, startX: x, orig: n.hitBeat, moved: false };
      S.dirty = true;
      return;
    }
    const row = Math.floor((y - TL.laneTop) / TL.laneH);
    if (row < 0 || row > 2 || !S.analysis) return;
    snapshot();
    const note = { id: 0, type: TYPE_ROWS[row], hitBeat: snapBeat(xb(x)) };
    S.notes.push(note);
    S.selected = note;
    drag = { kind: 'note', note, startX: x, orig: note.hitBeat, moved: true, fresh: true };
    changed();
  }
  function onTimelineMove(e) {
    if (!drag) return;
    const r = $('timeline').getBoundingClientRect();
    const x = e.clientX - r.left;
    if (drag.kind === 'seek') { seek(beatToTime(xb(x))); return; }
    const nb = snapBeat(drag.orig + (x - drag.startX) / S.view.pxPerBeat);
    if (nb !== drag.note.hitBeat) {
      if (!drag.moved) { snapshot(); drag.moved = true; }
      drag.note.hitBeat = nb;
      S.dirty = true;
    }
  }
  function onTimelineUp() {
    if (drag && drag.kind === 'note' && drag.moved) changed();
    drag = null;
  }
  function onTimelineWheel(e) {
    e.preventDefault();
    const r = e.currentTarget.getBoundingClientRect();
    if (e.ctrlKey) {
      const x = e.clientX - r.left, at = xb(x);
      const z = Math.max(12, Math.min(200, S.view.pxPerBeat * (e.deltaY < 0 ? 1.15 : 1 / 1.15)));
      S.view.pxPerBeat = z; $('zoom').value = z;
      S.view.scrollBeat = at - x / z;
    } else {
      S.view.scrollBeat += (e.deltaY + e.deltaX) / S.view.pxPerBeat * 0.6;
    }
    $('follow').checked = false;
    S.dirty = true;
  }
  function onOverviewDown(e) {
    if (!S.duration) return;
    const r = e.currentTarget.getBoundingClientRect();
    const t = ((e.clientX - r.left) / r.width) * S.duration;
    const vw = $('timeline').clientWidth / S.view.pxPerBeat;
    S.view.scrollBeat = timeToBeat(t) - vw / 2;
    if (!S.playing) S.pausedAt = t;
    S.dirty = true;
  }

  // ---------------- playtest (mirrors ChargeSmash3DGame.cs rules) ----------------
  function resetGame(fromBeat) {
    const G = {
      state: new Map(), // note id -> {resolved, result}
      holding: false, holdStart: 0, assigned: null, lockUntil: -1, requireFresh: false,
      score: 0, combo: 0, hearts: num('maxHearts', 3), tally: { Perfect: 0, Hit: 0, Weak: 0, Overcharge: 0, Miss: 0 },
      feedback: null, pulseAt: -1, dropAt: -1, dropFrom: 0, overFlash: 0, gameOver: false, bot: { pressedFor: null },
    };
    S.notes.forEach((n) => {
      // notes whose hold window already started are skipped
      const skip = n.hitBeat - C.t1Of(n.type) < fromBeat - 0.01;
      G.state.set(n.id, { resolved: skip, result: skip ? 'skip' : null });
    });
    S.game = G;
    renderTally();
  }
  const gst = (n) => (S.game.state.get(n.id) || { resolved: true });
  function firstUnresolved() { return S.notes.find((n) => !gst(n).resolved) || null; }

  function gameResult(kind, note, extra) {
    const G = S.game, sc = readMeta().scoringConfig;
    const mult = Math.min(1 + G.combo * sc.comboBonus, sc.comboCap);
    let text = kind, color = '#fff', earned = 0;
    if (kind === 'Perfect') { earned = Math.round(sc.baseScore * mult); G.combo++; text = `PERFECT +${earned}`; color = '#aef77a'; }
    else if (kind === 'Hit') { earned = Math.round(sc.baseScore * 0.6 * mult); G.combo = 0; text = `HIT +${earned}`; color = '#ffd466'; }
    else if (kind === 'Weak') { G.combo = 0; text = 'KHÔNG ĐỦ LỰC'; color = '#ffa646'; }
    else if (kind === 'Overcharge') { G.combo = 0; G.hearts--; text = 'QUÁ NĂNG LƯỢNG!'; color = '#ff5d5d'; }
    else if (kind === 'Miss') { G.combo = 0; G.hearts--; text = 'BỎ LỠ'; color = '#b8c1cc'; }
    G.score += earned;
    G.tally[kind]++;
    if (note) { const s = G.state.get(note.id); if (s) { s.resolved = true; s.result = kind; } }
    G.feedback = { text: text + (extra || ''), color, kind, until: performance.now() + 900 };
    S.dirty = true;
    if (G.hearts <= 0 && !$('noDeath').checked) { G.gameOver = true; pause(); G.feedback = { text: 'GAME OVER', color: '#ff5d5d', until: Infinity }; S.dirty = true; }
    renderTally();
  }

  function press(t) {
    const G = S.game;
    if (!G || G.gameOver || G.holding || G.requireFresh || t < G.lockUntil) return;
    G.holding = true; G.holdStart = t; G.dropAt = -1;
    G.assigned = firstUnresolved();
    // Unity TryPulseOnCircleMatch: pressing within ±tolerance of the moment the yellow ring reaches the 0 ring
    if (G.assigned) {
      const want = beatToTime(G.assigned.hitBeat) - C.t1Of(G.assigned.type) * beatSec();
      if (Math.abs(t - want) <= readMeta().scoringConfig.toleranceSec) G.pulseAt = performance.now();
    }
  }
  function release(t) {
    const G = S.game;
    if (!G) return;
    G.requireFresh = false;
    if (!G.holding) return;
    G.holding = false;
    G.dropFrom = chargeProgress(t - G.holdStart); G.dropAt = performance.now();
    const target = G.assigned;
    const sc = readMeta().scoringConfig;
    if (!target || gst(target).resolved) { gameResult('Miss', null, ' (không có vật)'); return; }
    const hitT = beatToTime(target.hitBeat);
    const dt = t - hitT;
    if (Math.abs(dt) > sc.toleranceSec) { gameResult('Miss', target, dt < 0 ? ` (thả sớm ${(-dt * 1000).toFixed(0)}ms)` : ` (thả muộn ${(dt * 1000).toFixed(0)}ms)`); return; }
    const held = t - G.holdStart, t1 = C.t1Of(target.type) * beatSec();
    if (held < t1 * sc.minHitRatio) gameResult('Weak', target);
    else if (Math.abs(held - t1) <= sc.toleranceSec) gameResult('Perfect', target);
    else gameResult('Hit', target, ` (giữ ${held > t1 ? 'dư' : 'thiếu'} ${(Math.abs(held - t1) * 1000).toFixed(0)}ms)`);
  }
  function chargeProgress(heldSec) { return Math.max(0, Math.min(1, heldSec / (T0() * beatSec()))); }

  function stepGame(t) {
    const G = S.game;
    if (!G || G.gameOver) return;
    const meta = readMeta();
    // bot: perfect hold
    if ($('bot').checked && S.mode === 'play') {
      const tgt = firstUnresolved();
      if (tgt && !G.holding) {
        const start = beatToTime(tgt.hitBeat) - C.t1Of(tgt.type) * beatSec();
        if (t >= start) { press(start); }
      }
      if (G.holding && G.assigned) {
        const hitT = beatToTime(G.assigned.hitBeat);
        if (t >= hitT) release(hitT);
      }
    }
    // overcharge
    if (G.holding) {
      const tgt = G.assigned;
      const t1 = (tgt ? C.t1Of(tgt.type) : 0.8) * beatSec();
      if (t - G.holdStart > t1 + meta.physicsConfig.overchargeMarginSec) {
        G.holding = false; G.requireFresh = true;
        G.lockUntil = t + meta.physicsConfig.overchargeLockBeats * beatSec();
        G.dropFrom = chargeProgress(t - G.holdStart); G.dropAt = performance.now();
        G.overFlash = 0.7;
        gameResult('Overcharge', tgt && !gst(tgt).resolved ? tgt : null);
      }
    }
    // passive miss: object left the belt (hitBeat + 1 beat)
    S.notes.forEach((n) => {
      const s = gst(n);
      if (!s.resolved && timeToBeat(t) >= n.hitBeat + 1) gameResult('Miss', n, ' (vật trôi qua)');
    });
  }

  function renderTally() {
    const G = S.game;
    if (!G) return;
    const t = G.tally;
    $('tally').innerHTML =
      `Điểm: <b>${G.score.toLocaleString('vi-VN')}</b><br>Combo: <b>${G.combo}</b><br>Tim: <b>${G.hearts}</b> / ${num('maxHearts', 3)}<br>` +
      `<span style="color:#aef77a">Perfect ${t.Perfect}</span> · <span style="color:#ffd466">Hit ${t.Hit}</span><br>` +
      `<span style="color:#ffa646">Weak ${t.Weak}</span> · <span style="color:#ff5d5d">Over ${t.Overcharge}</span> · Miss ${t.Miss}`;
  }

  // Unity hammer pose (ChargeSmash3DGame.HammerAngleForCharge): upright at 50 % of the bar,
  // nearly horizontal behind the pivot at 85 %, fully back at 100 %.
  function hammerDeg(p) {
    if (p <= 0.5) return -48 + (90 + 48) * (p / 0.5);
    if (p <= 0.85) return 90 + 80 * ((p - 0.5) / 0.35);
    return 170 + 10 * ((p - 0.85) / 0.15);
  }
  const RESULT_TABS = [['Miss', 'MISS', '#ff5950'], ['Weak', 'WEAK', '#ffa645'], ['Hit', 'HIT', '#ffd466'], ['Perfect', 'PERFECT', '#adff75'], ['Overcharge', 'OVERCHARGE', '#ff5fbf']];

  // Mirrors the Unity HUD: Charge Circle (fixed T2 ring + fixed 0 ring + moving yellow ring)
  // at the bottom-left, Charge Bar (3 = T0 beats wide, linear fill) next to it.
  function drawGame(t) {
    const { g, w, h } = fitCanvas($('game'));
    g.clearRect(0, 0, w, h);
    const G = S.game;
    const bs = beatSec();
    const beat = timeToBeat(t), T0b = T0();
    const sc = readMeta().scoringConfig, ph = readMeta().physicsConfig;
    const hudH = 66, botH = 96;
    const beltY = hudH + (h - hudH - botH) * 0.78, hammerX = w * 0.3, spawnX = w * 0.97, exitX = w * 0.12;

    // ---- scene: belt, capacitor, hammer, items ----
    g.fillStyle = '#20262f'; g.fillRect(0, beltY, w, 22);
    g.strokeStyle = '#38424f';
    const slat = 34, offs = ((beat * 30) % slat + slat) % slat;
    for (let x = w - offs; x > -slat; x -= slat) { g.beginPath(); g.moveTo(x, beltY); g.lineTo(x, beltY + 22); g.stroke(); }
    g.fillStyle = '#ffd25e22'; g.fillRect(hammerX - 22, beltY - 56, 44, 56);

    const tgt = G ? firstUnresolved() : null;               // Unity: FirstUnresolved(), also while holding
    const holding = !!(G && G.holding);
    const heldSec = holding ? t - G.holdStart : 0;
    const tgtType = tgt ? tgt.type : null;
    const t1 = tgt ? C.t1Of(tgtType) * bs : C.t1Of('soft') * bs;
    const barSec = T0b * bs;                                // bar length = T0 beats (Unity: FullChargeBeats = 3)

    if (G) {
      S.notes.forEach((n) => {
        const age = beat - (n.hitBeat - T0b);
        if (age < 0 || age > T0b + 1) return;               // lives until hitBeat + 1 beat (then counted as Miss)
        const s = gst(n);
        if (s.result === 'Perfect' || s.result === 'Hit') return;
        const x = age <= T0b ? spawnX + (hammerX - spawnX) * (age / T0b) : hammerX + (exitX - hammerX) * Math.min(1, age - T0b);
        drawItem(g, n.type, x, beltY, s.result);
      });
    }

    // capacitor with 4 LEDs (educational: lights up proportionally to hold / T1)
    const capX = w * 0.07, capY = beltY - 46;
    g.fillStyle = '#6b4a2b'; g.fillRect(capX - 14, capY, 28, 46);
    for (let i = 0; i < 4; i++) {
      const on = holding && heldSec / t1 >= (i + 1) / 4;
      g.fillStyle = on ? '#ffe36a' : '#3a3023'; g.fillRect(capX - 8, capY + 34 - i * 10, 16, 7);
    }

    // hammer
    let charge = holding ? Math.min(1, heldSec / barSec) : 0;
    if (G && !holding && G.dropAt >= 0) {
      const k = (performance.now() - G.dropAt) / 120;
      charge = k < 1 ? G.dropFrom * (1 - k * k) : 0;
    }
    const pivotX = hammerX - 62, pivotY = beltY - 46;
    const rest = Math.atan2(34, 62);
    const ang = rest - ((hammerDeg(charge) + 48) / 228) * (Math.PI * 0.95);
    g.save(); g.translate(pivotX, pivotY); g.rotate(ang);
    g.fillStyle = '#8a96a8'; g.fillRect(0, -3, 64, 6);
    g.fillStyle = '#c9d2de'; g.fillRect(58, -14, 22, 28);
    g.restore();
    g.fillStyle = '#556'; g.beginPath(); g.arc(pivotX, pivotY, 8, 0, Math.PI * 2); g.fill();

    // ---- Charge Circle (bottom-left) ----
    const R = 36, r0 = 12, ccx = 58, ccy = h - botH / 2;
    g.strokeStyle = '#ffffff55'; g.lineWidth = 2;
    g.beginPath(); g.arc(ccx, ccy, R, 0, Math.PI * 2); g.stroke();           // fixed T2 ring
    g.strokeStyle = '#ffffffcc';
    g.beginPath(); g.arc(ccx, ccy, r0, 0, Math.PI * 2); g.stroke();          // fixed 0 ring
    const t2b = T0b - (tgt ? C.t1Of(tgtType) : C.t1Of('soft'));               // T2 in beats
    const age = tgt ? Math.max(0, beat - (tgt.hitBeat - T0b)) : 0;           // item age since spawn
    const cp = t2b > 0 ? Math.min(1, age / t2b) : 1;
    g.strokeStyle = '#ffd25e'; g.lineWidth = 3;
    g.beginPath(); g.arc(ccx, ccy, R + (r0 - R) * cp, 0, Math.PI * 2); g.stroke();   // moving ring: T2 -> 0
    if (G && G.pulseAt >= 0) {                                                // accurate-press pulse
      const k = (performance.now() - G.pulseAt) / 650;
      if (k >= 1) G.pulseAt = -1;
      else {
        const e = k * k * (3 - 2 * k);
        g.strokeStyle = `rgba(255,247,158,${(0.95 * (1 - k)).toFixed(2)})`; g.lineWidth = 3;
        g.beginPath(); g.arc(ccx, ccy, r0 + (R * 1.45 - r0) * e, 0, Math.PI * 2); g.stroke();
      }
    }
    g.lineWidth = 1;
    g.fillStyle = '#e6e9ee'; g.font = '10px Segoe UI, sans-serif'; g.textAlign = 'center';
    g.fillText('0', ccx, ccy + 3); g.fillText('T2', ccx, ccy - R - 4); g.fillText('CHARGE', ccx, ccy + R + 11);
    g.textAlign = 'left';

    // ---- Charge Bar (bottom, T0 beats wide, linear fill) ----
    const barX = 116, barW = Math.max(100, w - barX - 16), barY = h - botH / 2 - 10, barH = 20;
    const X = (s) => barX + Math.min(1, s / barSec) * barW;
    g.fillStyle = '#1a2029'; g.fillRect(barX, barY, barW, barH);
    if (holding) {
      g.fillStyle = G.overFlash > 0 && Math.floor(G.overFlash * 15) % 2 === 0 ? '#ff3b3b' : '#29b6ff';
      g.fillRect(barX, barY + 3, Math.min(1, heldSec / barSec) * barW, barH - 6);
    }
    if (G && G.overFlash > 0) {
      G.overFlash -= 1 / 60;
      if (Math.floor(G.overFlash * 15) % 2 === 0) { g.fillStyle = '#ff3b3b66'; g.fillRect(barX, barY, barW, barH); }
    }
    // markers (Unity: minMarker, perfectMarker ±tolerance, overMarker)
    g.fillStyle = '#ffa645'; g.fillRect(X(t1 * sc.minHitRatio) - 1, barY - 5, 3, barH + 10);
    g.fillStyle = '#7ddc55cc'; g.fillRect(X(t1 - sc.toleranceSec), barY - 5, Math.max(3, X(t1 + sc.toleranceSec) - X(t1 - sc.toleranceSec)), barH + 10);
    g.fillStyle = '#ff5d5d'; g.fillRect(X(t1 + ph.overchargeMarginSec) - 1.5, barY - 5, 3, barH + 10);
    g.font = '10px Segoe UI, sans-serif';
    g.fillStyle = '#9be37c'; g.textAlign = 'center'; g.fillText('PERFECT', X(t1), barY - 9);
    g.fillStyle = '#ffa645'; g.fillText('tối thiểu', X(t1 * sc.minHitRatio), barY + barH + 15);
    g.fillStyle = '#ff7d7d'; g.fillText('quá tải', X(t1 + ph.overchargeMarginSec), barY + barH + 15);
    g.textAlign = 'right'; g.fillStyle = '#c7d0dc';
    const kindTxt = tgt ? `${C.TYPE_INFO[tgtType].label.toUpperCase()}  •  ${C.t1Of(tgtType)} BEAT` : '—';
    g.fillText(kindTxt, w - 16, barY - 9);
    g.textAlign = 'left';

    // ---- HUD ----
    if (G) {
      g.fillStyle = '#e6e9ee'; g.font = 'bold 16px Segoe UI, sans-serif';
      g.fillText(`SCORE ${G.score.toLocaleString('vi-VN')}`, 14, 22);
      g.fillStyle = '#ffd466'; g.font = '13px Segoe UI, sans-serif'; g.textAlign = 'center';
      g.fillText(`COMBO ${G.combo}  ×${Math.min(1 + G.combo * sc.comboBonus, sc.comboCap).toFixed(1)}`, w / 2, 22);
      g.textAlign = 'left';
      let hs = '';
      for (let i = 0; i < num('maxHearts', 3); i++) hs += i < G.hearts ? '♥' : '♡';
      g.fillStyle = '#ff4d5e'; g.font = '18px Segoe UI, sans-serif'; g.fillText(hs, w - 90, 24);
      // result tabs: the last result lights up
      const live = G.feedback && performance.now() < G.feedback.until ? G.feedback.kind : null;
      const tw = Math.min(96, (w - 40) / 5), tx0 = w / 2 - tw * 2.5;
      g.font = '10px Segoe UI, sans-serif'; g.textAlign = 'center';
      RESULT_TABS.forEach(([k, label, col], i) => {
        g.fillStyle = live === k ? col + '66' : '#171c21d0';
        g.fillRect(tx0 + i * tw, 32, tw - 2, 18);
        g.fillStyle = live === k ? '#fff' : '#9aa3ad';
        g.fillText(label, tx0 + i * tw + tw / 2 - 1, 45);
      });
      g.textAlign = 'left';
      if (G.feedback && performance.now() < G.feedback.until) {
        g.fillStyle = G.feedback.color; g.font = 'bold 20px Segoe UI, sans-serif';
        g.textAlign = 'center'; g.fillText(G.feedback.text, w / 2, hudH + 22); g.textAlign = 'left';
      } else if (!G.holding && S.mode === 'play') {
        g.fillStyle = '#ffdf7d'; g.font = '14px Segoe UI, sans-serif';
        g.textAlign = 'center'; g.fillText('GIỮ ĐỂ NẠP • THẢ ĐỂ ĐẬP', w / 2, hudH + 22); g.textAlign = 'left';
      }
      if (S.mode !== 'play' && !S.playing) {
        g.fillStyle = '#8b95a5'; g.font = '12px Segoe UI, sans-serif';
        g.fillText('Xem trước · bấm 🎮 Chơi thử (góc trên) để tự chơi bằng Space', w / 2 - 190, hudH + 44);
      }
    }
  }

  function drawItem(g, type, x, beltY, result) {
    const c = COL[type];
    g.globalAlpha = result === 'Miss' || result === 'Overcharge' ? 0.4 : result === 'Weak' ? 0.65 : 1;
    g.fillStyle = c;
    if (type === 'soft') { g.beginPath(); g.arc(x, beltY - 16, 16, 0, Math.PI * 2); g.fill(); }
    else if (type === 'medium') { g.fillRect(x - 14, beltY - 40, 28, 40); g.fillStyle = '#0003'; g.fillRect(x - 14, beltY - 30, 28, 4); }
    else { g.fillRect(x - 24, beltY - 30, 48, 30); g.fillStyle = '#0004'; for (let i = 0; i < 4; i++) g.fillRect(x - 19 + i * 11, beltY - 20, 6, 8); }
    if (result === 'Weak') { g.strokeStyle = '#000'; g.beginPath(); g.moveTo(x - 8, beltY - 30); g.lineTo(x + 2, beltY - 14); g.lineTo(x - 4, beltY - 4); g.stroke(); }
    g.globalAlpha = 1;
  }

  // ---------------- main loop ----------------
  function frame() {
    const t = heardTime();
    if (S.playing) {
      scheduleClicks();
      if (S.game) stepGame(t);
      if ($('follow').checked) {
        const vw = $('timeline').clientWidth / S.view.pxPerBeat;
        const pb = timeToBeat(t);
        if (pb > S.view.scrollBeat + vw * 0.7 || pb < S.view.scrollBeat) S.view.scrollBeat = pb - vw * 0.3;
      }
      S.dirty = true;
      $('clock').textContent = `${fmtTime(t)} · beat ${timeToBeat(t).toFixed(2)}`;
    }
    const wasDirty = S.dirty;
    if (S.dirty) {
      drawTimeline(); drawOverview(); updateNoteBar();
      if (!S.playing) $('clock').textContent = `${fmtTime(t)} · beat ${timeToBeat(t).toFixed(2)}`;
      S.dirty = false;
    }
    // the game canvas only needs a redraw while something moves (saves CPU when idle)
    const G = S.game, now = performance.now();
    const animating = G && (G.holding || G.overFlash > 0 || G.pulseAt >= 0 || (G.dropAt >= 0 && now - G.dropAt < 300) ||
      (G.feedback && isFinite(G.feedback.until) && now < G.feedback.until + 80));
    if (S.playing || wasDirty || animating) drawGame(t);
    requestAnimationFrame(frame);
  }

  // ---------------- import / export / draft ----------------
  async function exportJson() {
    const errs = lastIssues.filter((i) => i.level === 'error').length;
    if (!S.notes.length && !(await ask('Chart chưa có nốt nào. Vẫn xuất file?', 'Vẫn xuất', 'Quay lại'))) return;
    if (errs && !(await ask(`Chart còn ${errs} lỗi nên có thể không chơi được.\nBấm “Quay lại” rồi dùng 🔧 Tự sửa lỗi, hoặc vẫn xuất?`, 'Vẫn xuất', 'Quay lại'))) return;
    const lvl = currentLevel(true);
    const text = JSON.stringify(lvl, null, 2);
    const blob = new Blob([text], { type: 'application/json' });
    const a = document.createElement('a');
    a.href = URL.createObjectURL(blob);
    a.download = `${String(lvl.levelId).replace(/[^\w\-.]+/g, '_')}.json`;
    document.body.appendChild(a); a.click(); a.remove();
    setTimeout(() => URL.revokeObjectURL(a.href), 2000);
    S.exported = true; updateGuide();
    toast(`Đã xuất ${a.download} (${lvl.chart.length} nốt).\nĐặt vào project Unity và nhớ copy file nhạc tới “${lvl.audioTrack}”.`, 'ok', 8000);
  }

  function applyLevel(lvl) {
    const set = (id, v) => { if (v != null) $(id).value = v; };
    set('levelId', lvl.levelId); set('levelName', lvl.levelName); set('difficulty', lvl.difficulty);
    set('audioTrack', lvl.audioTrack); if (lvl.audioTrack) $('audioTrack').dataset.touched = '1';
    set('maxHearts', lvl.maxHearts); set('T0', lvl.travelTimeBeats);
    const p = lvl.physicsConfig || {}, s = lvl.scoringConfig || {};
    set('voltage', p.sourceVoltage); set('resistance', p.resistance); set('capacitance', p.capacitance); set('tau', p.tau);
    set('overMargin', p.overchargeMarginSec); set('overLock', p.overchargeLockBeats);
    set('baseScore', s.baseScore); set('tolerance', s.toleranceSec); set('minHit', s.minHitRatio);
    set('comboBonus', s.comboBonus); set('comboCap', s.comboCap);
    const ed = lvl.editor || {};
    if (ed.generator) { set('density', ed.generator.density); set('buffer', ed.generator.bufferBeats); set('genGrid', ed.generator.grid); set('seed', ed.generator.seed); }
    $('densityVal').textContent = Number($('density').value).toFixed(2);
    applyDiffDesc();
    S.downbeat = ed.downbeatBeat || 0; $('downbeat').value = String(S.downbeat);
    S.bpm = lvl.bpm; S.offsetMs = lvl.offsetMs;
    S.notes = (lvl.chart || []).map((n) => ({ id: n.id, type: n.type, hitBeat: n.hitBeat }));
    S.importedLevel = true;
    S.beatChecked = true;
    S.importedAudioName = ed.audioFile || null;
    if (S.env) applyTiming(S.bpm, S.offsetMs, false);
    $('bpm').value = S.bpm; $('offsetMs').value = S.offsetMs;
    changed();
    return ed.audioFile;
  }

  async function importJson(file) {
    try {
      const lvl = JSON.parse(await file.text());
      if (!Array.isArray(lvl.chart) || !lvl.bpm) throw new Error('Không đúng định dạng Level JSON (thiếu bpm/chart).');
      snapshot();
      const audio = applyLevel(lvl);
      S.exported = false;
      if (!S.buffer) toast(`Đã nạp chart (${lvl.chart.length} nốt). Hãy mở file nhạc${audio ? ` “${audio}”` : ''} để nghe và chỉnh — BPM / điểm bắt đầu nhịp trong JSON sẽ được giữ nguyên.`, 'info', 8000);
      else toast(`Đã nạp chart “${lvl.levelId}” (${lvl.chart.length} nốt).`, 'ok');
    } catch (err) { toast('Lỗi đọc JSON: ' + err.message, 'err', 7000); }
  }

  let draftTimer = 0;
  function saveDraftSoon() { clearTimeout(draftTimer); draftTimer = setTimeout(saveDraft, 600); }
  function saveDraft() {
    try { localStorage.setItem(DRAFT_KEY, JSON.stringify(currentLevel(true))); } catch (e) { /* storage unavailable */ }
  }
  function restoreDraft() {
    let raw = null;
    try { raw = localStorage.getItem(DRAFT_KEY); } catch (e) { return; }
    if (!raw) return;
    try {
      const lvl = JSON.parse(raw);
      if (!lvl.chart || !lvl.chart.length) return;
      applyLevel(lvl);
      $('songName').textContent = `Đã khôi phục bản nháp "${lvl.levelId}" (${lvl.chart.length} nốt) — mở lại file nhạc ${lvl.editor && lvl.editor.audioFile ? '"' + lvl.editor.audioFile + '"' : ''} để tiếp tục`;
    } catch (e) { /* ignore broken draft */ }
  }

  // ---------------- misc UI ----------------
  function enableControls(on) {
    ['btnPlay', 'btnStop', 'btnExport', 'bpm', 'offsetMs', 'btnRefit', 'btnTap', 'downbeat', 'btnGenerate', 'btnDice', 'btnCheckBeat']
      .forEach((id) => { $(id).disabled = !on; });
    document.querySelectorAll('[data-bpm],[data-off]').forEach((b) => { b.disabled = !on; });
  }
  function showBusy(text) { $('busyText').textContent = text; $('busy').hidden = false; }
  function hideBusy() { $('busy').hidden = true; }
  const nextFrame = () => new Promise((r) => requestAnimationFrame(() => setTimeout(r, 30)));

  function setMode(m) {
    S.mode = m;
    $('modeEdit').classList.toggle('active', m === 'edit');
    $('modePlay').classList.toggle('active', m === 'play');
    $('editHints').style.display = m === 'edit' ? '' : 'none';
    resetGame(timeToBeat(songTime()));
    S.dirty = true;
    if (m === 'play' && S.buffer) { const from = Math.max(0, beatToTime(timeToBeat(songTime()) - T0() - 1)); seek(from); }
  }

  function tap() {
    const now = performance.now();
    if (S.taps.length && now - S.taps[S.taps.length - 1] > 2000) S.taps = [];
    S.taps.push(now);
    if (S.taps.length >= 4) {
      const iv = [];
      for (let i = 1; i < S.taps.length; i++) iv.push(S.taps[i] - S.taps[i - 1]);
      const recent = iv.slice(-8);
      const bpm = 60000 / (recent.reduce((a, b) => a + b, 0) / recent.length);
      $('btnTap').textContent = `👆 Tap ${bpm.toFixed(1)}`;
      if (S.taps.length >= 8) { setBpmFit(A.round(bpm * S.rate, 1)); S.taps = []; }
    } else {
      $('btnTap').textContent = `👆 Tap… ${S.taps.length}`;
    }
  }

  // ---------------- friendly UI helpers ----------------
  function toast(msg, kind, ms) {
    const el = document.createElement('div');
    el.className = 'toast ' + (kind || 'info');
    el.textContent = msg;
    $('toasts').appendChild(el);
    setTimeout(() => el.remove(), ms || 4500);
    while ($('toasts').children.length > 4) $('toasts').firstChild.remove();
  }

  function ask(msg, okLabel, cancelLabel) {
    return new Promise((resolve) => {
      const d = $('ask');
      $('askMsg').textContent = msg; $('askOk').textContent = okLabel || 'OK'; $('askCancel').textContent = cancelLabel || 'Huỷ';
      d.returnValue = '';
      d.onclose = () => resolve(d.returnValue === 'ok');
      d.showModal();
    });
  }

  function applyDiffDesc() {
    const p = C.PRESETS[$('difficulty').value];
    if (p) $('diffDesc').textContent = `Nốt cách nhau ${p.minGap}–${p.maxGap} beat · nghỉ tối thiểu ${p.buffer} beat` + (p.grid === 2 ? ' · có nốt ở nửa beat' : '');
  }

  // The banner always says what to do next.
  function updateGuide() {
    const errs = lastIssues.filter((i) => i.level === 'error').length;
    let step, text, cls = '', action = null, focus = null;
    if (!S.buffer) { step = 1; focus = 'sec1'; text = 'Bắt đầu: kéo thả file nhạc vào cửa sổ, hoặc bấm “🎵 Mở nhạc”.'; }
    else if (!S.beatChecked) {
      step = 2; focus = 'sec1';
      text = 'Tool đã dò nhịp. Hãy nghe thử xem tiếng click có khớp nhạc không — nếu lệch thì chỉnh ÷2/×2 BPM hoặc ±ms ở mục 1.';
      action = { label: '🔔 Nghe thử nhịp', fn: checkBeat };
    } else if (!S.notes.length) {
      step = 3; focus = 'sec2'; text = 'Chưa có nốt nào. Chọn độ khó rồi bấm “✨ Gợi ý nốt”.';
      action = { label: '✨ Gợi ý nốt', fn: () => generate(true) };
    } else if (errs) {
      step = 4; focus = 'sec3'; cls = 'bad'; text = `Chart còn ${errs} lỗi (không chơi được). Bấm “🔧 Tự sửa lỗi” để tool xử lý giúp.`;
      action = { label: '🔧 Tự sửa lỗi', fn: fixIssues };
    } else if (!S.exported) {
      step = 4; cls = 'ok';
      text = `Chart có ${S.notes.length} nốt, hợp lệ ✔. Sửa tay trên timeline nếu muốn, thử “🎮 Chơi thử”, rồi xuất.`;
      action = { label: '💾 Xuất JSON', fn: exportJson };
    } else { step = 6; cls = 'ok'; text = 'Đã xuất JSON ✔. Đặt file vào Unity và copy file nhạc theo đường dẫn đã ghi.'; }
    document.querySelectorAll('#steps li').forEach((li) => {
      const n = Number(li.dataset.step);
      li.className = n < step ? 'done' : n === step ? 'now' : '';
    });
    $('guideText').textContent = text; $('guideText').className = 'guide-text ' + cls;
    const btn = $('guideAction');
    btn.hidden = !action;
    if (action) { btn.textContent = action.label; btn.onclick = action.fn; }
    ['sec1', 'sec2', 'sec3', 'sec4'].forEach((id) => $(id).classList.toggle('focus', id === focus));
  }

  function checkBeat() {
    if (!S.buffer) return;
    $('metronome').checked = true;
    const first = S.analysis ? Math.max(0, S.analysis.beats.findIndex((b) => b.loudN > 0.1)) : 0;
    S.view.scrollBeat = first - 2; $('follow').checked = true;
    S.beatChecked = true;
    play(Math.max(0, beatToTime(first) - 0.5));
    updateGuide();
    toast('Đang phát có tiếng click. Nếu click lệch khỏi nhịp trống/bass: thử ÷2 / ×2 BPM hoặc ±1 / ±10 ms (không cần dừng nhạc).', 'info', 7000);
  }

  function fixIssues() {
    const res = C.autoFix(currentLevel(false), { bufferBeats: num('buffer', 0.5), audioDurationSec: S.duration || null });
    if (!res.changes.length) { toast('Không còn gì tool tự sửa được. Hãy nhìn các cảnh báo và dời nốt bằng tay.', 'warn'); return; }
    snapshot(); S.notes = res.chart; S.selected = null; changed();
    const list = res.changes.slice(0, 6).map((c) => '• ' + c.msg).join('\n');
    toast(`Đã sửa ${res.changes.length} chỗ (Ctrl+Z để hoàn tác):\n${list}${res.changes.length > 6 ? `\n… và ${res.changes.length - 6} chỗ nữa` : ''}`, 'ok', 9000);
  }

  // The bar is always visible (no layout jump while dragging); its buttons just switch on when a note is selected.
  function updateNoteBar() {
    const n = S.selected && S.notes.includes(S.selected) && S.mode === 'edit' ? S.selected : null;
    $('noteBar').classList.toggle('idle', !n);
    ['nbSoft', 'nbMedium', 'nbHard', 'nbLeft', 'nbRight', 'nbDel'].forEach((id) => { $(id).disabled = !n; });
    if (!n) { $('nbTitle').textContent = S.mode === 'edit' ? 'Click vào một nốt để sửa nhanh ở đây' : 'Đang ở chế độ Chơi thử'; ['soft', 'medium', 'hard'].forEach((t) => { $('nb' + t[0].toUpperCase() + t.slice(1)).style.borderColor = ''; }); return; }
    $('nbTitle').textContent = `Nốt #${n.id} · ${C.TYPE_INFO[n.type].label} · beat ${n.hitBeat}`;
    ['soft', 'medium', 'hard'].forEach((t) => { $('nb' + t[0].toUpperCase() + t.slice(1)).style.borderColor = n.type === t ? COL[t] : ''; });
  }
  function selectedAction(fn) {
    const n = S.selected;
    if (!n || !S.notes.includes(n)) return;
    snapshot(); fn(n); changed();
  }

  function hasFiles(e) { return e.dataTransfer && Array.from(e.dataTransfer.types || []).includes('Files'); }
  async function handleFiles(files) {
    const json = files.find((f) => /\.json$/i.test(f.name) || f.type === 'application/json');
    const audio = files.find((f) => f.type.startsWith('audio/') || /\.(mp3|wav|ogg|m4a|flac|aac)$/i.test(f.name));
    if (!json && !audio) { toast('File này không dùng được. Hãy thả file nhạc (.mp3 .wav .ogg) hoặc Level JSON.', 'warn'); return; }
    if (json) await importJson(json);
    if (audio) await loadAudioFile(audio);
  }

  function bind() {
    $('audioFile').onchange = (e) => { const f = e.target.files[0]; if (f) loadAudioFile(f); e.target.value = ''; };
    $('jsonFile').onchange = (e) => { const f = e.target.files[0]; if (f) importJson(f); e.target.value = ''; };
    $('btnPlay').onclick = togglePlay;
    $('btnStop').onclick = () => { stop(); resetGame(0); S.view.scrollBeat = -2; S.dirty = true; };
    $('modeEdit').onclick = () => setMode('edit');
    $('modePlay').onclick = () => setMode('play');
    $('btnUndo').onclick = undo; $('btnRedo').onclick = redo;
    $('btnHelp').onclick = () => $('help').showModal();
    $('btnCheckBeat').onclick = checkBeat;
    $('btnFix').onclick = fixIssues;
    $('btnDice').onclick = () => { $('seed').value = Math.floor(Math.random() * 9000) + 1; if (S.analysis) generate(true); };
    $('nbSoft').onclick = () => selectedAction((n) => { n.type = 'soft'; });
    $('nbMedium').onclick = () => selectedAction((n) => { n.type = 'medium'; });
    $('nbHard').onclick = () => selectedAction((n) => { n.type = 'hard'; });
    $('nbLeft').onclick = () => selectedAction((n) => { n.hitBeat = A.round(n.hitBeat - 1 / S.view.snap, 3); });
    $('nbRight').onclick = () => selectedAction((n) => { n.hitBeat = A.round(n.hitBeat + 1 / S.view.snap, 3); });
    $('nbDel').onclick = () => selectedAction((n) => { S.notes.splice(S.notes.indexOf(n), 1); S.selected = null; });
    $('metronome').addEventListener('change', () => { if ($('metronome').checked) S.beatChecked = S.beatChecked || S.playing; });
    // drag & drop of audio / JSON anywhere on the page
    let depth = 0;
    window.addEventListener('dragenter', (e) => { if (hasFiles(e)) { e.preventDefault(); depth++; $('drop').hidden = false; } });
    window.addEventListener('dragover', (e) => { if (hasFiles(e)) e.preventDefault(); });
    window.addEventListener('dragleave', (e) => { if (hasFiles(e)) { depth = Math.max(0, depth - 1); if (!depth) $('drop').hidden = true; } });
    window.addEventListener('drop', (e) => {
      if (!hasFiles(e)) return;
      e.preventDefault(); depth = 0; $('drop').hidden = true;
      handleFiles(Array.from(e.dataTransfer.files));
    });
    $('btnExport').onclick = exportJson;
    $('btnGenerate').onclick = () => generate(true);
    $('btnRefit').onclick = () => setBpmFit(S.bpm);
    $('btnTap').onclick = tap;
    $('bpm').onchange = () => { const v = num('bpm', S.bpm); if (v >= 30 && v <= 300) setBpmFit(v); };
    $('offsetMs').onchange = () => { snapshot(); applyTiming(S.bpm, num('offsetMs', S.offsetMs), true); };
    document.querySelectorAll('[data-off]').forEach((b) => {
      b.onclick = () => applyTiming(S.bpm, S.offsetMs + Number(b.dataset.off), true);
    });
    document.querySelectorAll('[data-bpm]').forEach((b) => {
      b.onclick = () => setBpmFit(A.round(b.dataset.bpm === 'half' ? S.bpm / 2 : S.bpm * 2, 3));
    });
    $('downbeat').onchange = () => { S.downbeat = Number($('downbeat').value); S.dirty = true; saveDraftSoon(); };
    $('density').oninput = () => { $('densityVal').textContent = Number($('density').value).toFixed(2); };
    $('difficulty').onchange = () => { applyPreset(); changed(); };
    $('btnGenerate').title = 'Tạo lại toàn bộ nốt theo độ khó & số lượng đã chọn (Ctrl+Z để quay lại)';
    $('levelName').oninput = () => { $('levelName').dataset.touched = '1'; };
    $('audioTrack').oninput = () => { $('audioTrack').dataset.touched = '1'; };
    $('levelId').addEventListener('input', () => {
      if (!$('audioTrack').dataset.touched) $('audioTrack').value = 'Audio/Tracks/' + $('levelId').value.trim();
    });
    // tau = R x C (kept in sync; still editable)
    ['resistance', 'capacitance'].forEach((id) => $(id).addEventListener('change', () => {
      const tau = num('resistance', 1000) * num('capacitance', 0.001);
      if (isFinite(tau) && tau > 0) $('tau').value = A.round(tau, 4);
    }));
    ['levelId', 'levelName', 'audioTrack', 'T0', 'maxHearts', 'voltage', 'resistance', 'capacitance', 'tau', 'overMargin', 'overLock',
      'baseScore', 'tolerance', 'minHit', 'comboBonus', 'comboCap', 'buffer'].forEach((id) => { $(id).addEventListener('change', changed); });
    $('rate').onchange = () => { const t = songTime(); S.rate = Number($('rate').value); if (S.playing) play(t); };
    $('snap').onchange = () => { S.view.snap = Number($('snap').value); S.dirty = true; };
    $('zoom').oninput = () => {
      const vw = $('timeline').clientWidth, center = xb(vw / 2);
      S.view.pxPerBeat = Number($('zoom').value); S.view.scrollBeat = center - vw / 2 / S.view.pxPerBeat; S.dirty = true;
    };

    const tl = $('timeline');
    tl.addEventListener('mousedown', onTimelineDown);
    window.addEventListener('mousemove', onTimelineMove);
    window.addEventListener('mouseup', onTimelineUp);
    tl.addEventListener('wheel', onTimelineWheel, { passive: false });
    tl.addEventListener('contextmenu', (e) => e.preventDefault());
    $('overview').addEventListener('mousedown', onOverviewDown);

    const game = $('game');
    game.addEventListener('pointerdown', (e) => {
      if (S.mode !== 'play') return;
      e.preventDefault(); game.setPointerCapture(e.pointerId);
      if (!S.playing) { play(); return; }
      press(heardTime());
    });
    game.addEventListener('pointerup', () => { if (S.mode === 'play' && S.playing) release(heardTime()); });

    window.addEventListener('keydown', (e) => { if (e.key === 'F1') { e.preventDefault(); $('help').showModal(); } });
    const isTyping = (el) => {
      if (el.tagName === 'SELECT' || el.tagName === 'TEXTAREA') return true;
      return el.tagName === 'INPUT' && !['checkbox', 'radio', 'range', 'button', 'file'].includes(el.type);
    };
    window.addEventListener('keydown', (e) => {
      if (isTyping(e.target)) return;
      // a focused button/checkbox must not also react to Space/Enter
      if ((e.code === 'Space' || e.code === 'Enter') && e.target !== document.body) { e.preventDefault(); e.target.blur(); }
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'z') { e.preventDefault(); undo(); return; }
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'y') { e.preventDefault(); redo(); return; }
      if (S.mode === 'play') {
        if (e.code === 'Space') { e.preventDefault(); if (!e.repeat && S.playing) press(heardTime()); return; }
        if (e.code === 'Enter') { e.preventDefault(); togglePlay(); return; }
      } else if (e.code === 'Space') { e.preventDefault(); togglePlay(); return; }
      if (e.key === 'Home') { seek(0); S.view.scrollBeat = -2; return; }
      if (e.key.toLowerCase() === 'm') { $('metronome').checked = !$('metronome').checked; return; }
      if (e.key.toLowerCase() === 't' && !$('btnTap').disabled) { tap(); return; }
      const sel = S.selected;
      if (!sel || S.mode !== 'edit') return;
      if (e.key === 'Delete' || e.key === 'Backspace') { snapshot(); S.notes.splice(S.notes.indexOf(sel), 1); S.selected = null; changed(); }
      else if (e.key === '1' || e.key === '2' || e.key === '3') { snapshot(); sel.type = C.TYPES[Number(e.key) - 1]; changed(); }
      else if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') {
        e.preventDefault(); snapshot();
        sel.hitBeat = A.round(sel.hitBeat + (e.key === 'ArrowLeft' ? -1 : 1) / S.view.snap, 3); changed();
      } else if (e.key === 'Escape') { S.selected = null; S.dirty = true; }
    });
    window.addEventListener('keyup', (e) => {
      if (isTyping(e.target)) return;
      if (e.code === 'Space') e.preventDefault();
      if (S.mode === 'play' && e.code === 'Space') { if (S.playing) release(heardTime()); }
    });
    window.addEventListener('resize', () => { S.dirty = true; });
  }

  bind();
  applyPreset();
  updateGuide();
  restoreDraft();
  resetGame(0);
  changed();
  requestAnimationFrame(frame);
})();
