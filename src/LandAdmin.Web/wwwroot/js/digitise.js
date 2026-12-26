// Turns a paper plan into a boundary. The server works out every figure; this page collects what is typed or traced.
(async function () {
  const NS = 'http://www.w3.org/2000/svg', $ = (id) => document.getElementById(id), root = $('plan'), { entry, canAdopt, pdf } = landData('entry');
  const all = (selector) => [...document.querySelectorAll(selector)];
  const val = (id) => number($(id)?.value);
  let step = entry ? 2 : 1, way = entry?.method ?? (pdf ? 'BearingsAndDistances' : 'Traced'), known = entry?.trace?.knownSide ? 'length' : 'coords';
  let pins = entry?.trace?.corners.map((c) => [c.x, c.y]) ?? [], result = null, turn = 0;

  // Fill in what was entered last time.
  $('grid').value = entry?.grid ?? 'Wgs84Utm31';
  if (entry?.lengthUnit?.toLowerCase() === 'foot') $('unit').value = 'Foot';
  const put = (id, v) => { if ($(id) && v !== null && v !== undefined) $(id).value = v; };
  entry?.trace?.controls?.slice(0, 2).forEach((c, i) => { put(`e${i + 1}`, c.easting); put(`n${i + 1}`, c.northing); });
  put('kd', entry?.trace?.knownSide?.distance); put('kb', entry?.trace?.knownSide?.bearing);
  put('se', entry?.traverse?.startEasting); put('sn', entry?.traverse?.startNorthing);

  function addRow(table, values = ['', '', '']) {
    const row = document.createElement('tr'), names = table === 'legs' ? ['From beacon', 'Bearing', 'Length'] : ['Beacon', 'Easting', 'Northing'];
    names.forEach((name, i) => {
      const input = document.createElement('input');
      input.className = 'inp'; input.value = values[i] ?? ''; input.setAttribute('aria-label', name);
      if (i === 2 || table === 'corners' && i === 1) input.inputMode = 'decimal';
      row.insertCell().append(input);
    });
    const cut = document.createElement('button');
    cut.type = 'button'; cut.className = 'link'; cut.textContent = 'Remove'; cut.addEventListener('click', () => { row.remove(); soon(); });
    row.insertCell().append(cut);
    $(table).append(row);
  }
  const legs = entry?.traverse?.legs.map((l) => [l.from, l.bearing, l.distance]) ?? Array(4).fill(['', '', '']);
  const typed = entry?.corners?.map((c) => [c.label, c.easting, c.northing]) ?? Array(4).fill(['', '', '']);
  legs.forEach((l) => addRow('legs', l)); typed.forEach((c) => addRow('corners', c));
  const rows = (table) => [...$(table).rows].map((r) => [...r.querySelectorAll('input')].map((i) => i.value.trim())).filter((r) => r.some(Boolean));

  /** What to send, or the reason there is nothing to send yet. */
  function request() {
    const base = { method: way, grid: $('grid').value, lengthUnit: $('unit').value };
    if (way === 'Coordinates') {
      const r = rows('corners');
      if (r.length < 3) return 'Enter at least three corners.';
      if (r.some((c) => number(c[1]) === null || number(c[2]) === null)) return 'Every corner needs an easting and a northing.';
      return { ...base, corners: r.map((c) => ({ label: c[0] || null, easting: number(c[1]), northing: number(c[2]) })) };
    }
    if (way === 'BearingsAndDistances') {
      const r = rows('legs');
      if (r.length < 3) return 'Enter at least three lines.';
      if (r.some((l) => !l[1] || number(l[2]) === null)) return 'Every line needs a bearing and a length.';
      return { ...base, traverse: { startEasting: val('se'), startNorthing: val('sn'), legs: r.map((l) => ({ from: l[0] || null, bearing: l[1], distance: number(l[2]) })), adjust: true } };
    }
    const corners = pins.map((p, i) => ({ label: String(i + 1), x: p[0], y: p[1] })), [a, b] = pins;
    if (known === 'length') {
      if (!(val('kd') > 0)) return 'Go back to Position and enter the length from corner 1 to corner 2.';
      return { ...base, trace: { corners, knownSide: { fromX: a[0], fromY: a[1], toX: b[0], toY: b[1], distance: val('kd'), bearing: $('kb').value.trim() || null } } };
    }
    const figures = ['e1', 'n1', 'e2', 'n2'].map(val);
    if (figures.includes(null)) return 'Go back to Position and enter the coordinates of corners 1 and 2.';
    return { ...base, trace: { corners, controls: [{ x: a[0], y: a[1], easting: figures[0], northing: figures[1] }, { x: b[0], y: b[1], easting: figures[2], northing: figures[3] }] } };
  }

  const dms = (d) => { const m = Math.round(d * 60) % 21600; return `${Math.floor(m / 60)}°${String(m % 60).padStart(2, '0')}'`; };
  const list = (box, title, items) => {
    box.hidden = !items.length; box.replaceChildren();
    if (!items.length) return;
    const strong = document.createElement('b'), ul = document.createElement('ul');
    strong.textContent = title;
    items.forEach((t) => { const li = document.createElement('li'); li.textContent = t; ul.append(li); });
    box.append(strong, ul);
  };
  const stated = () => { const n = val('stated'); return n > 0 ? { quantity: n, unit: $('stated-unit').value } : null; };

  async function work() {
    const mine = ++turn, sent = request();
    result = null;
    if (typeof sent === 'string') { show(sent); return; }
    try {
      const answer = await sendJson(root.dataset.preview, sent);
      if (mine !== turn) return;
      result = answer; show();
    } catch (e) { if (mine === turn) show(e.message); }
  }
  const soon = later(work, 350);

  function show(why = '') {
    const m = result?.squareMetres ?? null, given = stated(), printed = given ? given.quantity * { SquareMetre: 1, Hectare: 10000, Acre: 4046.8564224 }[given.unit] : null;
    $('area').textContent = m === null ? 'Not yet' : `${metres(m)} m²`;
    $('three').textContent = m === null ? 'Not yet' : `${metres(m)} m², ${metres(m / 4046.8564224, 2)} acres, ${metres(m / 10000, 2)} ha`;
    $('gap-row').hidden = way !== 'BearingsAndDistances' || !result; $('gap').textContent = result ? `${metres(result.misclosure ?? 0, 2)} m` : '';
    const off = m === null || !printed ? null : 100 * (m - printed) / printed, good = off !== null && Math.abs(off) <= 1;
    $('verdict').textContent = why || (off === null ? 'Enter the area on the plan to compare.' : good ? 'Matches the paper plan.' : `${metres(Math.abs(off), 1)}% ${off > 0 ? 'more' : 'less'} than the plan. ${way === 'Traced' ? 'Check each corner.' : 'Check the figures.'}`);
    $('verdict').style.color = good ? 'var(--good)' : why || off !== null ? 'var(--error)' : '';
    // The server also compares the area, but with the one saved before.
    list($('warnings'), 'Check against the paper', (result?.warnings ?? []).filter((w) => !w.startsWith('The plan states')));
    list($('problem'), 'This has to be put right first', result ? [result.blocker, ...result.conflicts].filter(Boolean) : []);
    $('traced').replaceChildren(...pins.map((_, i) => {
      const row = document.createElement('tr'), side = result?.sides[i];
      [`${i + 1} to ${(i + 1) % pins.length + 1}`, side ? dms(side.bearing) : '', side ? `${metres(side.metres, 2)} m` : ''].forEach((t) => { row.insertCell().textContent = t; });
      const cell = row.insertCell();
      if (pins.length > 3) { const cut = document.createElement('button'); cut.type = 'button'; cut.className = 'link'; cut.textContent = 'Remove'; cut.setAttribute('aria-label', `Remove corner ${i + 1}`); cut.addEventListener('click', () => { pins.splice(i, 1); draw(); soon(); }); cell.append(cut); }
      return row;
    }));
    const shape = $('shape');
    shape.hidden = way === 'Traced' || !result; shape.replaceChildren();
    if (!shape.hidden) new LandMap(shape, { boundary: result.corners.map((c) => [c.easting, c.northing]), plots: [] });
    buttons();
  }

  // The scan, with the corners drawn in its own pixels.
  const scan = $('scan');
  let size = null, view = null, held = null;
  if (scan) {
    const image = new Image();
    image.src = scan.dataset.href;
    try { await image.decode(); size = [image.naturalWidth, image.naturalHeight]; } catch { $('verdict').textContent = 'The scan could not be shown.'; }
    if (size) {
      if (!pins.length) pins = [[.2, .75], [.2, .25], [.7, .25], [.7, .75]].map(([x, y]) => [x * size[0], y * size[1]]);
      view = [0, 0, ...size];
      scan.addEventListener('pointerdown', (e) => {
        const add = e.target.closest('.add'), pin = e.target.closest('.pin');
        if (add) { const i = +add.dataset.at; pins.splice(i + 1, 0, middle(i)); held = i + 1; } else if (pin) held = +pin.dataset.at; else held = { x: e.clientX, y: e.clientY, view: [...view] };
        scan.setPointerCapture(e.pointerId); draw();
      });
      scan.addEventListener('pointermove', (e) => {
        if (held === null) return;
        const p = new DOMPoint(e.clientX, e.clientY).matrixTransform(scan.getScreenCTM().inverse());
        if (typeof held === 'number') pins[held] = [Math.min(size[0], Math.max(0, p.x)), Math.min(size[1], Math.max(0, p.y))];
        else { const k = scan.getScreenCTM().a; view[0] = held.view[0] - (e.clientX - held.x) / k; view[1] = held.view[1] - (e.clientY - held.y) / k; }
        draw();
      });
      const drop = () => { if (typeof held === 'number') soon(); held = null; };
      scan.addEventListener('pointerup', drop); scan.addEventListener('pointercancel', drop);
      const zoom = (by, x = view[0] + view[2] / 2, y = view[1] + view[3] / 2) => { const w = Math.min(size[0], Math.max(size[0] / 12, view[2] / by)), k = w / view[2]; view = w === size[0] ? [0, 0, ...size] : [x - (x - view[0]) * k, y - (y - view[1]) * k, w, view[3] * k]; draw(); };
      $('in').addEventListener('click', () => zoom(1.5)); $('out').addEventListener('click', () => zoom(1 / 1.5));
      scan.addEventListener('wheel', (e) => { e.preventDefault(); const p = new DOMPoint(e.clientX, e.clientY).matrixTransform(scan.getScreenCTM().inverse()); zoom(e.deltaY < 0 ? 1.2 : 1 / 1.2, p.x, p.y); }, { passive: false });
      new ResizeObserver(draw).observe(scan);
    }
  }
  function middle(i) { const a = pins[i], b = pins[(i + 1) % pins.length]; return [(a[0] + b[0]) / 2, (a[1] + b[1]) / 2]; }

  function draw() {
    if (!size) return;
    scan.setAttribute('viewBox', view.join(' '));
    const make = (name, attributes, parent = scan) => { const n = document.createElementNS(NS, name); for (const k in attributes) n.setAttribute(k, attributes[k]); parent.append(n); return n; };
    if (!scan.querySelector('image')) make('image', { href: scan.dataset.href, width: size[0], height: size[1] });
    [...scan.children].slice(1).forEach((n) => n.remove());
    if (way !== 'Traced') return;
    const px = 1 / (Math.min(scan.clientWidth / view[2], scan.clientHeight / view[3]) || 1);
    make('polygon', { points: pins.map((p) => p.join(',')).join(' '), class: 'shape' });
    if (step === 2) pins.forEach((_, i) => { const [cx, cy] = middle(i), g = make('g', { class: 'add', 'data-at': i }); make('circle', { cx, cy, r: 16 * px, fill: 'transparent' }, g); make('circle', { cx, cy, r: 6 * px, fill: '#fff', stroke: '#4B2A59', 'stroke-width': 2 * px }, g); });
    pins.slice(0, step === 1 ? 2 : pins.length).forEach(([cx, cy], i) => {
      // A ring with a hole, so the beacon under it can still be seen.
      const g = make('g', { class: 'pin', 'data-at': i });
      make('circle', { cx, cy, r: 22 * px, fill: 'transparent' }, g);
      make('circle', { cx, cy, r: 9 * px, fill: 'none', stroke: '#fff', 'stroke-width': 6 * px }, g); make('circle', { cx, cy, r: 9 * px, fill: 'none', stroke: '#4B2A59', 'stroke-width': 3 * px }, g); make('circle', { cx, cy, r: 1.5 * px, fill: '#D21F3C' }, g);
      make('rect', { x: cx + 11 * px, y: cy - 27 * px, width: 22 * px, height: 20 * px, rx: 4 * px, fill: '#4B2A59' }, g);
      make('text', { x: cx + 22 * px, y: cy - 12 * px, 'font-size': 14 * px, 'font-weight': 700, 'text-anchor': 'middle', fill: '#fff' }, g).textContent = i + 1;
    });
  }

  function buttons() {
    const ready = !!result && !result.blocker && !result.conflicts.length;
    $('next').textContent = step === 1 ? 'Next: corners' : step === 2 ? 'Next: save' : canAdopt ? 'Save as the land’s boundary' : 'Save for a surveyor or manager to adopt';
    $('next').disabled = step === 3 && (canAdopt ? !ready : !result);
    $('back').hidden = step === 1; $('draft').hidden = !result || step === 3 && !canAdopt;
  }

  function page() {
    all('[data-page]').forEach((p) => { p.hidden = +p.dataset.page !== step; });
    all('#steps button').forEach((b) => { b.classList.toggle('done', +b.dataset.step <= step); b.toggleAttribute('aria-current', +b.dataset.step === step); });
    all('[data-way]').forEach((b) => b.setAttribute('aria-pressed', String(b.dataset.way === way)));
    all('[data-way-page]').forEach((p) => { p.hidden = p.dataset.wayPage !== way; });
    all('[data-known]').forEach((b) => b.setAttribute('aria-pressed', String(b.dataset.known === known)));
    all('[data-known-page]').forEach((p) => { p.hidden = p.dataset.knownPage !== known; });
    if ($('known-help')) $('known-help').textContent = known === 'coords' ? 'Drag pins 1 and 2 onto two corners whose coordinates are printed on the plan. This sets the scale and the true position.' : 'Drag pins 1 and 2 onto the ends of a side whose length is written on the plan. This sets the scale, but not where the land is.';
    $('minna').hidden = !$('grid').value.startsWith('Minna'); $('start').hidden = $('grid').value === 'Local';
    draw(); buttons();
  }

  async function save(adopt) {
    const boundary = request();
    if (typeof boundary === 'string') { show(boundary); return; }
    $('next').disabled = $('draft').disabled = true;
    try {
      const { url } = await sendJson(root.dataset.save, { title: { planNumber: $('number').value.trim() || null, surveyorName: $('surveyor').value.trim() || null, surveyedOn: $('surveyed').value || null, statedArea: stated() }, boundary, adopt });
      location.href = url;
    } catch (e) { list($('problem'), 'It was not saved', [e.message]); $('next').disabled = $('draft').disabled = false; }
  }

  $('steps').addEventListener('click', (e) => { const b = e.target.closest('button'); if (b) { step = +b.dataset.step; page(); } });
  $('next').addEventListener('click', () => { if (step < 3) { step++; page(); } else save(canAdopt); });
  $('back').addEventListener('click', () => { step--; page(); });
  $('draft').addEventListener('click', () => save(false));
  root.addEventListener('click', (e) => {
    const b = e.target.closest('[data-way], [data-known], [data-add]');
    if (!b) return;
    if (b.dataset.way) way = b.dataset.way;
    if (b.dataset.known) { known = b.dataset.known; if (known === 'length' && !$('grid').value.startsWith('Local')) $('grid').value = 'Local'; }
    if (b.dataset.add) addRow(b.dataset.add);
    page(); soon();
  });
  root.addEventListener('input', (e) => { if (e.target.closest('[data-page="3"]')) return; if (e.target.id.startsWith('stated')) { show(); return; } soon(); });
  $('grid').addEventListener('change', page);
  page(); work();
})();
