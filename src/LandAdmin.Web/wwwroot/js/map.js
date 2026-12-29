// Draws an estate from positions in metres. The data is { boundary, plots: [{ id, label, name, state, corners }], road }.
(function () {
  const NS = 'http://www.w3.org/2000/svg';
  let count = 0;

  function make(name, attributes, parent) {
    const node = document.createElementNS(NS, name);
    for (const key in attributes) node.setAttribute(key, attributes[key]);
    if (parent) parent.appendChild(node);
    return node;
  }

  const area = (p) => Math.abs(p.reduce((sum, a, i) => { const b = p[(i + 1) % p.length]; return sum + a[0] * b[1] - b[0] * a[1]; }, 0)) / 2;

  function centre(p) {
    let x = 0, y = 0, twice = 0;
    p.forEach((a, i) => { const b = p[(i + 1) % p.length], c = a[0] * b[1] - b[0] * a[1]; twice += c; x += (a[0] + b[0]) * c; y += (a[1] + b[1]) * c; });
    return Math.abs(twice) < 1e-9 ? p[0] : [x / (3 * twice), y / (3 * twice)];
  }

  const inside = ([x, y], p) => p.reduce((yes, a, i) => { const b = p[(i + 1) % p.length]; return (a[1] > y) !== (b[1] > y) && x < (b[0] - a[0]) * (y - a[1]) / (b[1] - a[1]) + a[0] ? !yes : yes; }, false);

  class LandMap {
    constructor(host, data, { live = false, near = [], fill = false, onPick = null } = {}) {
      this.host = host; this.fill = fill; this.onPick = onPick; this.live = live; this.picked = new Set(); this.nodes = new Map();
      const all = [data.boundary, ...data.plots.map((p) => p.corners)].flat();
      if (all.length === 0) return;
      // Positions are hundreds of thousands of metres from the grid's origin, so draw from the land's own corner.
      this.west = Math.min(...all.map((p) => p[0])); this.north = Math.max(...all.map((p) => p[1]));
      const id = 'm' + ++count;
      this.svg = make('svg', { role: 'img', 'aria-label': host.dataset.label || 'Map of the land', preserveAspectRatio: fill ? 'xMidYMid slice' : 'xMidYMid meet' }, host);
      const sizes = data.plots.map((p) => Math.sqrt(area(p.corners))).sort((a, b) => a - b);
      const stripe = (sizes[sizes.length >> 1] || 20) / 5;
      const defs = make('defs', {}, this.svg);
      const pattern = make('pattern', { id: id + 'late', width: stripe, height: stripe, patternUnits: 'userSpaceOnUse', patternTransform: 'rotate(45)' }, defs);
      make('rect', { width: stripe, height: stripe, fill: '#EDB64B' }, pattern);
      make('rect', { width: stripe * 0.28, height: stripe, fill: '#1B1420' }, pattern);
      if (data.boundary.length) {
        make('polygon', { points: this.points(data.boundary) }, make('clipPath', { id: id + 'in' }, defs));
        make('polygon', { points: this.points(data.boundary), fill: '#B4CF92' }, this.svg);
        this.plant(data.boundary);
        // The ground between plots is road, so each plot is laid on a wide strip of it that stops at the boundary.
        const roads = make('g', { 'clip-path': `url(#${id}in)`, fill: '#E6CDB2', stroke: '#E6CDB2', 'stroke-width': 2 * (data.road || 9), 'stroke-linejoin': 'miter' }, this.svg);
        data.plots.filter((p) => p.state !== 'farm' && area(p.corners) < 4000).forEach((p) => make('polygon', { points: this.points(p.corners) }, roads));
      }
      this.layer = make('g', {}, this.svg);
      this.lateFill = `url(#${id}late)`;
      data.plots.forEach((p) => this.add(p));
      if (data.boundary.length) make('polygon', { points: this.points(data.boundary), class: 'edge' }, this.svg);
      this.beacons = data.boundary.map((p) => { const [cx, cy] = this.at(p); return make('circle', { cx, cy, r: 1, class: 'beacon' }, this.svg); });
      this.home = this.frame(near.length ? data.plots.filter((p) => near.includes(p.id)).flatMap((p) => p.corners) : all, near.length ? 1.6 : 0.07);
      const whole = this.frame(all, 0.07);
      if (this.home.w > whole.w) this.home = whole;
      this.view = { ...this.home };
      if (live) this.listen();
      new ResizeObserver(() => this.show()).observe(host);
      this.show();
    }

    at([x, y]) { return [x - this.west, this.north - y]; }
    points(corners) { return corners.map((p) => this.at(p).map((n) => n.toFixed(2)).join(',')).join(' '); }

    frame(corners, margin) {
      const p = corners.map((c) => this.at(c)), x = Math.min(...p.map((c) => c[0])), y = Math.min(...p.map((c) => c[1]));
      const w = Math.max(...p.map((c) => c[0])) - x, h = Math.max(...p.map((c) => c[1])) - y, m = Math.max(w, h) * margin;
      return { x: x - m, y: y - m, w: w + 2 * m, h: h + 2 * m };
    }

    /** Trees outside the boundary. They are only decoration, so they are always in the same places and never on the land. */
    plant(boundary) {
      const land = boundary.map((p) => this.at(p)), { x, y, w, h } = this.frame(boundary, 0), middle = [x + w / 2, y + h / 2], size = Math.max(w, h) / 100;
      const trees = make('g', { 'aria-hidden': 'true' }, this.svg);
      let seed = 7, planted = 0;
      const next = () => (seed = (seed * 16807) % 2147483647) / 2147483647;
      for (let i = 0; i < 600 && planted < 90; i++) {
        const p = [x - w * 0.5 + next() * w * 2, y - h * 0.4 + next() * h * 1.8], r = size * (0.7 + next() * 0.8);
        const near = [middle[0] + (p[0] - middle[0]) * 0.93, middle[1] + (p[1] - middle[1]) * 0.93];
        if (inside(near, land) || inside(p, land) || Math.sin(p[0] / (12 * size)) + Math.cos(p[1] / (10 * size)) < -0.2) continue;
        planted++;
        make('circle', { cx: p[0] + r * 0.35, cy: p[1] + r * 0.4, r, fill: '#2C4214', 'fill-opacity': 0.22 }, trees);
        make('circle', { cx: p[0], cy: p[1], r, fill: '#6B9447' }, trees);
        make('circle', { cx: p[0] - r * 0.25, cy: p[1] - r * 0.28, r: r * 0.55, fill: '#86AF5E' }, trees);
      }
    }

    add(plot) {
      const g = make('g', { class: `plot ${plot.state}`, 'data-id': plot.id }, this.layer);
      const shape = make('polygon', { points: this.points(plot.corners) }, g);
      if (plot.state === 'late') shape.setAttribute('fill', this.lateFill);
      make('title', {}, shape).textContent = [plot.label, plot.name, plot.about].filter(Boolean).join(', ');
      const [x, y] = this.at(centre(plot.corners)), east = plot.corners.map((p) => p[0]), wide = Math.max(...east) - Math.min(...east);
      const font = Math.min(Math.sqrt(area(plot.corners)) * 0.22, wide * 1.3 / plot.label.length);
      const label = make('text', { x, y: y + font * 0.35, 'font-size': font }, g);
      label.textContent = plot.label;
      if (plot.name && font * plot.name.length * 0.35 < wide) {
        label.setAttribute('y', y);
        make('text', { x, y: y + font * 0.7, 'font-size': font * 0.5 }, g).textContent = plot.name;
      }
      this.nodes.set(plot.id, { g, plot, font });
    }

    show() {
      const v = this.view, box = this.host.getBoundingClientRect();
      if (!box.width) return;
      this.svg.setAttribute('viewBox', `${v.x} ${v.y} ${v.w} ${v.h}`);
      this.scale = Math[this.fill ? 'max' : 'min'](box.width / v.w, box.height / v.h);
      const dot = (box.width > 420 ? 5 : 0) / this.scale;
      this.beacons.forEach((b) => b.setAttribute('r', dot));
      this.nodes.forEach(({ g, font }) => g.querySelectorAll('text').forEach((t) => { t.style.display = font * this.scale < 6 ? 'none' : ''; }));
      if (this.bar) {
        const most = 120 / this.scale, power = 10 ** Math.floor(Math.log10(most)), metres = [5, 2, 1].map((n) => n * power).find((n) => n <= most);
        this.bar.style.width = metres * this.scale + 'px';
        this.bar.textContent = metres >= 1000 ? metres / 1000 + ' km' : metres + ' m';
      }
    }

    zoom(by, cx = this.view.x + this.view.w / 2, cy = this.view.y + this.view.h / 2) {
      const v = this.view, w = Math.min(this.home.w, Math.max(this.home.w / 40, v.w / by)), k = w / v.w;
      this.view = k === 1 ? v : w === this.home.w ? { ...this.home } : { x: cx - (cx - v.x) * k, y: cy - (cy - v.y) * k, w, h: v.h * k };
      this.show();
    }

    listen() {
      this.host.classList.add('live');
      this.bar = document.createElement('div'); this.bar.className = 'map-scale'; this.bar.setAttribute('aria-hidden', 'true');
      const north = document.createElement('div'); north.className = 'map-north'; north.innerHTML = '<svg width="16" height="26" viewBox="0 0 16 26" style="position:static;width:16px;height:26px;display:inline-block" aria-hidden="true"><path d="M8 1 15 25 8 19 1 25Z" fill="#1B1420"/></svg><br>N';
      const tools = document.createElement('div'); tools.className = 'map-tools';
      [['+', 'Zoom in', 1.6], ['−', 'Zoom out', 1 / 1.6]].forEach(([text, label, by]) => {
        const button = document.createElement('button');
        button.type = 'button'; button.className = 'step'; button.textContent = text; button.setAttribute('aria-label', label);
        button.addEventListener('click', () => this.zoom(by));
        tools.append(button);
      });
      this.host.append(this.bar, north, tools);

      const down = new Map();
      let moved = false, spread = 0;
      const ground = (e) => { const p = new DOMPoint(e.clientX, e.clientY).matrixTransform(this.svg.getScreenCTM().inverse()); return [p.x, p.y]; };
      const apart = () => { const [a, b] = [...down.values()]; return Math.hypot(a.x - b.x, a.y - b.y); };
      this.svg.addEventListener('pointerdown', (e) => {
        if (down.size === 0) moved = false;
        down.set(e.pointerId, { x: e.clientX, y: e.clientY });
        if (down.size === 2) { spread = apart(); moved = true; }
      });
      window.addEventListener('pointermove', (e) => {
        const last = down.get(e.pointerId);
        if (!last) return;
        const dx = e.clientX - last.x, dy = e.clientY - last.y;
        if (!moved && Math.hypot(dx, dy) < 5) return;
        moved = true;
        down.set(e.pointerId, { x: e.clientX, y: e.clientY });
        if (down.size === 2) { const now = apart(), [x, y] = ground(e); if (spread) this.zoom(now / spread, x, y); spread = now; return; }
        this.view = { ...this.view, x: this.view.x - dx / this.scale, y: this.view.y - dy / this.scale };
        this.show();
      });
      ['pointerup', 'pointercancel'].forEach((name) => window.addEventListener(name, (e) => down.delete(e.pointerId)));
      this.svg.addEventListener('wheel', (e) => { e.preventDefault(); this.zoom(e.deltaY < 0 ? 1.2 : 1 / 1.2, ...ground(e)); }, { passive: false });
      this.svg.addEventListener('click', (e) => {
        const plot = e.target.closest('.plot');
        if (!moved && plot && this.onPick) this.onPick(plot.dataset.id);
      });
    }

    select(ids, picked = false) {
      this.nodes.forEach(({ g }, id) => { const on = ids.includes(id); g.classList.toggle('sel', on); g.classList.toggle('picked', on && picked); if (on) this.layer.append(g); });
    }
    filter(state) { this.nodes.forEach(({ g, plot }) => g.classList.toggle('dim', !!state && plot.state !== state)); }

    /** Draws a piece that is only being tried out. */
    draft(corners) {
      this.extra?.remove();
      this.extra = corners && corners.length ? make('polygon', { points: this.points(corners), class: 'extra' }, this.svg) : null;
    }
  }

  window.LandMap = LandMap;
  window.landData = (id) => JSON.parse(document.getElementById(id).textContent);
  window.pairs = (corners) => corners.map((c) => [c.east, c.north]);

  document.querySelectorAll('.map[data-still]').forEach((host) => {
    const mine = (host.dataset.mine || '').split(' ').filter(Boolean);
    const map = new LandMap(host, window.landData(host.dataset.still), { near: host.dataset.near ? mine : [], fill: !!host.dataset.fill });
    if (map.svg && mine.length) map.select(mine);
  });
})();
