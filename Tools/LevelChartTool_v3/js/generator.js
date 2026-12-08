/*
 * Charge & Smash — Chart generator, validator and Level JSON (GDD schema)
 * Pure functions, no DOM. Browser: window.CSChart. Node: module.exports.
 *
 * Time model (GDD "Thành phần level"):
 *   - every time is in beats; beat 0 = the first beat of the grid = audio time offsetMs.
 *   - spawnBeat = hitBeat - T0 ; Charge Circle closes at spawnBeat + T2 = hitBeat - T1
 *   - the player holds from (hitBeat - T1) to hitBeat.
 * Playability rule used here (stricter than the GDD's hitBeat[k+1] >= hitBeat[k]):
 *   holdStart[k+1] = hitBeat[k+1] - T1[k+1] >= hitBeat[k] + bufferBeats
 */
(function (root) {
  'use strict';

  const TYPES = ['soft', 'medium', 'hard'];
  const TYPE_INFO = {
    soft:   { t1: 0.8, label: 'Mềm',       color: '#7bd88f' },
    medium: { t1: 1.4, label: 'Trung bình', color: '#f2c14e' },
    hard:   { t1: 2.0, label: 'Cứng',       color: '#ef6f6c' },
  };

  const GDD_DEFAULTS = {
    travelTimeBeats: 3.0,
    maxHearts: 3,
    physicsConfig: { sourceVoltage: 5.0, resistance: 1000, capacitance: 0.001, tau: 1.0, overchargeMarginSec: 0.35, overchargeLockBeats: 1.2 },
    scoringConfig: { baseScore: 100, toleranceSec: 0.1, minHitRatio: 0.7, comboBonus: 0.1, comboCap: 2.0 },
  };

  // Generator presets per difficulty. Gaps are in beats between consecutive hitBeats.
  const PRESETS = {
    Easy:   { minGap: 4,   maxGap: 8, buffer: 1.0, grid: 1, mix: { soft: 0.55, medium: 0.35, hard: 0.10 }, leadInBeats: 4 },
    Normal: { minGap: 2,   maxGap: 6, buffer: 0.5, grid: 1, mix: { soft: 0.40, medium: 0.35, hard: 0.25 }, leadInBeats: 2 },
    Hard:   { minGap: 1.5, maxGap: 4, buffer: 0.5, grid: 2, mix: { soft: 0.35, medium: 0.35, hard: 0.30 }, leadInBeats: 1 },
    Expert: { minGap: 1.25,maxGap: 3, buffer: 0.25,grid: 2, mix: { soft: 0.30, medium: 0.35, hard: 0.35 }, leadInBeats: 1 },
  };

  const MIN_CIRCLE_BEATS = 0.5; // T2 shorter than this gives no readable cue

  function t1Of(type) { return TYPE_INFO[type] ? TYPE_INFO[type].t1 : 0.8; }

  function mulberry32(seed) {
    let a = seed >>> 0;
    return function () {
      a = (a + 0x6d2b79f5) >>> 0;
      let t = a;
      t = Math.imul(t ^ (t >>> 15), t | 1);
      t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
      return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
    };
  }

  /**
   * Suggest a chart from an analysis (see analysis.js).
   * settings: { difficulty, density (0..1), travelTimeBeats, bufferBeats?, grid?, seed?,
   *             downbeatPhase?, startBeat?, endBeat?, mix? }
   * returns [{ id, type, hitBeat, why }]
   */
  function suggest(analysis, settings) {
    const preset = PRESETS[settings.difficulty] || PRESETS.Normal;
    const T0 = settings.travelTimeBeats || GDD_DEFAULTS.travelTimeBeats;
    const buffer = settings.bufferBeats != null ? settings.bufferBeats : preset.buffer;
    const grid = settings.grid || preset.grid;
    const density = settings.density != null ? settings.density : 0.5;
    const mix = settings.mix || preset.mix;
    const rand = mulberry32(settings.seed || 1);
    const bpb = analysis.beatsPerBar || 4;
    const down = settings.downbeatPhase != null ? settings.downbeatPhase : analysis.downbeatPhase || 0;
    const beats = analysis.beats;
    const lastBeat = beats.length - 1;

    // Playable range: skip silent intro/outro; first hit needs spawnBeat >= 0.
    const firstMusic = beats.findIndex((b) => b.loudN > 0.1);
    let lastMusic = lastBeat;
    while (lastMusic > 0 && beats[lastMusic].loudN < 0.1) lastMusic--;
    const startBeat = settings.startBeat != null ? settings.startBeat
      : Math.max(Math.ceil(T0 + preset.leadInBeats), firstMusic);
    const endBeat = settings.endBeat != null ? settings.endBeat : Math.max(startBeat, lastMusic - 1);

    // Gap shrinks with musical intensity and the density slider.
    const minGapFloor = Math.max(TYPE_INFO.soft.t1 + buffer, preset.minGap);
    function gapAt(beatIdx) {
      const b = beats[Math.max(0, Math.min(lastBeat, Math.round(beatIdx)))];
      const energy = Math.max(0, Math.min(1, 0.65 * b.intensity + 0.35 * density + (density - 0.5) * 0.6));
      return preset.maxGap - (preset.maxGap - minGapFloor) * energy;
    }

    // Candidates on the grid with a musical "value"
    const cands = [];
    for (let k = Math.ceil(startBeat * grid); k <= Math.floor(endBeat * grid); k++) {
      const pos = k / grid;
      const isOn = Math.abs(pos - Math.round(pos)) < 1e-6;
      let accent, low, b;
      if (isOn) {
        b = beats[Math.round(pos)];
        accent = b.onset; low = b.low;
      } else {
        b = beats[Math.floor(pos)];
        accent = b.offOnset * 0.9; low = 0;
      }
      const inBar = ((Math.round(Math.floor(pos)) - down) % bpb + bpb) % bpb;
      let metric = 0;
      if (isOn && inBar === 0) metric = 0.45;
      else if (isOn && inBar === bpb / 2) metric = 0.25;
      else if (isOn) metric = 0.08;
      else metric = -0.2;
      const value = 0.6 * Math.min(accent, 2) + 0.35 * Math.min(low, 2) + metric + 0.25 * b.intensity + rand() * 0.05;
      cands.push({ pos, value, accent, low, intensity: b.intensity, inBar, isOn });
    }

    // Weighted interval scheduling (DP): maximise sum(value - lambda) with gap >= gapAt(next)
    const lambda = 0.35 + (1 - density) * 0.5;
    const n = cands.length;
    const best = new Float64Array(n + 1);
    const take = new Int8Array(n + 1);
    const prevIdx = new Int32Array(n + 1);
    for (let i = 1; i <= n; i++) {
      const c = cands[i - 1];
      const g = gapAt(c.pos);
      // last candidate j with pos <= c.pos - g  (binary search)
      let lo = 0, hi = i - 1;
      while (lo < hi) {
        const mid = (lo + hi + 1) >> 1;
        if (cands[mid - 1].pos <= c.pos - g + 1e-9) lo = mid; else hi = mid - 1;
      }
      const withIt = best[lo] + (c.value - lambda);
      if (withIt > best[i - 1]) { best[i] = withIt; take[i] = 1; prevIdx[i] = lo; }
      else { best[i] = best[i - 1]; take[i] = 0; prevIdx[i] = i - 1; }
    }
    const chosen = [];
    for (let i = n; i > 0;) {
      if (take[i]) { chosen.push(cands[i - 1]); i = prevIdx[i]; } else i--;
    }
    chosen.reverse();

    // Type assignment: strong accents after a long run-up -> hard (big wind-up for a big hit)
    const strengths = chosen.map((c) => 0.55 * c.value + 0.25 * c.intensity + (c.inBar === 0 && c.isOn ? 0.2 : 0));
    const sorted = strengths.slice().sort((a, b) => a - b);
    const qSoft = sorted[Math.floor(mix.soft * (sorted.length - 1))] ?? 0;
    const qMed = sorted[Math.floor((mix.soft + mix.medium) * (sorted.length - 1))] ?? 0;

    const notes = [];
    let prevHit = -Infinity, run = 0, prevType = null;
    chosen.forEach((c, i) => {
      const s = strengths[i];
      let type = s <= qSoft ? 'soft' : s <= qMed ? 'medium' : 'hard';
      const room = c.pos - prevHit - buffer; // max T1 that still fits
      const allowed = (t) => t1Of(t) <= room + 1e-9 && T0 - t1Of(t) >= MIN_CIRCLE_BEATS - 1e-9;
      // downgrade until it fits
      const order = ['hard', 'medium', 'soft'];
      let idx = order.indexOf(type);
      while (idx < order.length - 1 && !allowed(order[idx])) idx++;
      type = order[idx];
      // avoid more than 3 identical types in a row (keeps the hold length varied)
      if (type === prevType) run++; else run = 1;
      if (run > 3) {
        const alt = order.find((t) => t !== type && allowed(t));
        if (alt) { type = alt; run = 1; }
      }
      prevType = type;
      prevHit = c.pos;
      notes.push({
        type,
        hitBeat: round3(c.pos),
        why: (c.inBar === 0 && c.isOn ? 'phách mạnh' : c.isOn ? 'phách' : 'nửa phách') +
          ` · accent ${c.accent.toFixed(2)} · bass ${c.low.toFixed(2)} · năng lượng ${c.intensity.toFixed(2)}`,
      });
    });
    return renumber(notes);
  }

  function renumber(notes) {
    notes.sort((a, b) => a.hitBeat - b.hitBeat);
    notes.forEach((n, i) => { n.id = i + 1; });
    return notes;
  }

  /**
   * validate(level, opts) -> [{ level: 'error'|'warn'|'info', noteId?, msg }]
   * opts: { bufferBeats, audioDurationSec }
   */
  function validate(level, opts) {
    opts = opts || {};
    const issues = [];
    const T0 = level.travelTimeBeats;
    const bpm = level.bpm;
    const beatSec = 60 / bpm;
    const buffer = opts.bufferBeats != null ? opts.bufferBeats : 0;
    const tol = level.scoringConfig.toleranceSec;
    const chart = level.chart.slice().sort((a, b) => a.hitBeat - b.hitBeat);

    issues.push({ level: 'info', msg: `1 beat = ${(beatSec * 1000).toFixed(0)} ms · dung sai Perfect ±${tol}s = ±${(tol / beatSec).toFixed(2)} beat` });
    TYPES.forEach((t) => {
      const t2 = T0 - t1Of(t);
      if (t2 < MIN_CIRCLE_BEATS)
        issues.push({ level: 'warn', msg: `T0 = ${T0}: vật ${TYPE_INFO[t].label} có T2 = ${t2.toFixed(1)} beat — Charge Circle gần như không kịp báo hiệu` });
    });

    for (let i = 0; i < chart.length; i++) {
      const n = chart[i];
      const t1 = t1Of(n.type);
      if (!TYPE_INFO[n.type]) issues.push({ level: 'error', noteId: n.id, msg: `#${n.id}: type "${n.type}" không hợp lệ (soft|medium|hard)` });
      if (n.hitBeat - T0 < 0) issues.push({ level: 'error', noteId: n.id, msg: `#${n.id}: spawnBeat = ${(n.hitBeat - T0).toFixed(2)} < 0 (vật phải xuất hiện trước khi nhạc bắt đầu)` });
      if (opts.audioDurationSec && level.offsetMs / 1000 + n.hitBeat * beatSec > opts.audioDurationSec)
        issues.push({ level: 'error', noteId: n.id, msg: `#${n.id}: hitBeat ${n.hitBeat} nằm sau khi bài nhạc kết thúc` });
      if (i > 0) {
        const p = chart[i - 1];
        if (n.hitBeat === p.hitBeat) issues.push({ level: 'error', noteId: n.id, msg: `#${n.id}: trùng hitBeat với #${p.id}` });
        const holdStart = n.hitBeat - t1;
        const slack = holdStart - p.hitBeat; // beats between releasing previous and starting this hold
        const tolBeats = tol / beatSec; // the player may release the previous note up to +tolerance late
        if (slack < 0)
          issues.push({ level: 'error', noteId: n.id, msg: `#${n.id}: muốn Perfect phải bấm giữ ở beat ${holdStart.toFixed(2)} — trước khi thả #${p.id} (beat ${p.hitBeat}); nút vẫn đang giữ cho vật trước nên không thể Perfect` });
        else if (slack < Math.max(buffer, tolBeats))
          issues.push({ level: 'warn', noteId: n.id, msg: `#${n.id}: chỉ có ${slack.toFixed(2)} beat (${(slack * beatSec * 1000).toFixed(0)} ms) giữa lúc thả #${p.id} và lúc bắt đầu giữ — dưới mức đệm ${Math.max(buffer, tolBeats).toFixed(2)} beat (thả #${p.id} trễ nhất +${tol}s)` });
      }
    }
    return issues;
  }

  /**
   * autoFix(level, opts) -> { chart, changes: [{ msg }] }
   * Repairs every error validate() would report, changing as little as possible:
   *   1. notes before the music starts (spawnBeat < 0) or after the song ends -> removed
   *   2. duplicated hitBeat -> later one removed
   *   3. hold of the next note would start before the previous release -> make the next note shorter
   *      (hard -> medium -> soft); if even "soft" does not fit, remove it
   *   4. buffer warnings: shorten the type when that makes room (never removes notes for this)
   * opts: { bufferBeats, audioDurationSec }
   */
  function autoFix(level, opts) {
    opts = opts || {};
    const T0 = level.travelTimeBeats, beatSec = 60 / level.bpm;
    const buffer = opts.bufferBeats != null ? opts.bufferBeats : 0;
    const changes = [];
    const label = (n) => `#${n.id} (beat ${n.hitBeat})`;
    let chart = level.chart.map((n) => Object.assign({}, n)).sort((a, b) => a.hitBeat - b.hitBeat);

    chart = chart.filter((n) => {
      if (!TYPE_INFO[n.type]) { n.type = 'soft'; changes.push({ msg: `${label(n)}: kiểu lạ → đổi thành Mềm` }); }
      if (n.hitBeat - T0 < 0) { changes.push({ msg: `Xoá ${label(n)}: vật phải xuất hiện từ trước khi nhạc bắt đầu` }); return false; }
      if (opts.audioDurationSec && level.offsetMs / 1000 + n.hitBeat * beatSec > opts.audioDurationSec) {
        changes.push({ msg: `Xoá ${label(n)}: nằm sau khi bài nhạc kết thúc` }); return false;
      }
      return true;
    });

    const order = ['hard', 'medium', 'soft'];
    const out = [];
    chart.forEach((n) => {
      const prev = out[out.length - 1];
      if (!prev) { out.push(n); return; }
      if (Math.abs(n.hitBeat - prev.hitBeat) < 1e-9) { changes.push({ msg: `Xoá ${label(n)}: trùng vị trí với #${prev.id}` }); return; }
      const room = n.hitBeat - prev.hitBeat; // beats available for this hold
      const fits = (type, need) => t1Of(type) <= room - need + 1e-9;
      const from = n.type;
      let idx = order.indexOf(n.type);
      while (idx < order.length - 1 && !fits(order[idx], buffer)) idx++;
      if (!fits(order[idx], 0)) {
        changes.push({ msg: `Xoá ${label(n)}: quá sát #${prev.id}, ngay cả vật Mềm cũng không kịp giữ` });
        return;
      }
      if (order[idx] !== from) {
        n.type = order[idx];
        changes.push({ msg: `${label(n)}: ${TYPE_INFO[from].label} → ${TYPE_INFO[n.type].label} cho kịp thời gian giữ sau #${prev.id}` });
      }
      out.push(n);
    });
    return { chart: renumber(out), changes };
  }

  function stats(level) {
    const c = { soft: 0, medium: 0, hard: 0 };
    level.chart.forEach((n) => { c[n.type] = (c[n.type] || 0) + 1; });
    const beatSec = 60 / level.bpm;
    const ch = level.chart;
    const span = ch.length > 1 ? (ch[ch.length - 1].hitBeat - ch[0].hitBeat) * beatSec : 0;
    const gaps = [];
    for (let i = 1; i < ch.length; i++) gaps.push(ch[i].hitBeat - ch[i - 1].hitBeat);
    return {
      count: ch.length, byType: c, durationSec: span,
      notesPerMinute: span > 0 ? (ch.length - 1) / (span / 60) : 0,
      minGapBeats: gaps.length ? Math.min.apply(null, gaps) : 0,
      avgGapBeats: gaps.length ? gaps.reduce((a, b) => a + b, 0) / gaps.length : 0,
      maxScore: maxScore(level),
    };
  }

  // Max score if every note is Perfect (combo multiplier uses combo BEFORE the hit, per GDD)
  function maxScore(level) {
    const s = level.scoringConfig;
    let total = 0;
    for (let i = 0; i < level.chart.length; i++) total += Math.round(s.baseScore * Math.min(1 + i * s.comboBonus, s.comboCap));
    return total;
  }

  /** Build the Level JSON exactly in the GDD schema (+ an optional "editor" block). */
  function buildLevelJson(meta, chart, extra) {
    const level = {
      levelId: meta.levelId,
      levelName: meta.levelName,
      difficulty: meta.difficulty,
      audioTrack: meta.audioTrack,
      bpm: meta.bpm,
      offsetMs: meta.offsetMs,
      maxHearts: meta.maxHearts,
      travelTimeBeats: meta.travelTimeBeats,
      physicsConfig: Object.assign({}, meta.physicsConfig),
      scoringConfig: Object.assign({}, meta.scoringConfig),
      chart: chart.slice().sort((a, b) => a.hitBeat - b.hitBeat).map((n, i) => ({ id: i + 1, type: n.type, hitBeat: round3(n.hitBeat) })),
    };
    if (extra) level.editor = extra;
    return level;
  }

  function round3(x) { return Math.round(x * 1000) / 1000; }

  const api = { TYPES, TYPE_INFO, GDD_DEFAULTS, PRESETS, MIN_CIRCLE_BEATS, t1Of, suggest, validate, stats, maxScore, buildLevelJson, renumber, autoFix };
  if (typeof module !== 'undefined' && module.exports) module.exports = api;
  else root.CSChart = api;
})(typeof window !== 'undefined' ? window : globalThis);
