// Draws the layout again on the server's figures each time a size changes, so what is shown is what is saved.
(function () {
  const form = document.getElementById('layout'), host = document.getElementById('map'), data = landData('land'), $ = (id) => document.getElementById(id);
  let turn = 0;

  async function draw() {
    const mine = ++turn, read = (name) => number(form.elements[name].value) ?? 0;
    $('save').disabled = true;
    try {
      const layout = await sendJson(form.dataset.preview, { plotWidthFeet: read('PlotWidthFeet'), plotDepthFeet: read('PlotDepthFeet'), roadFeet: read('RoadFeet') });
      if (mine !== turn) return;
      const all = layout.plotsSquareMetres + layout.restSquareMetres, n = layout.plots.length, share = (m) => all > 0 ? `${metres(100 * m / all)}%` : '0%';
      host.replaceChildren();
      new LandMap(host, { boundary: data.boundary, road: Math.max(1, read('RoadFeet') * 0.3048), plots: [...data.plots, ...layout.plots.map((p, i) => ({ id: 'new' + i, label: p.label, state: 'free', about: 'New', corners: pairs(p.corners) }))] }, { live: true });
      $('count').textContent = `${metres(n)} ${n === 1 ? 'plot' : 'plots'}`;
      $('each').textContent = `${metres(layout.plotSquareMetres)} m²`;
      $('used').textContent = share(layout.plotsSquareMetres);
      $('rest').textContent = share(layout.restSquareMetres);
      $('error').hidden = true;
      $('save').disabled = n === 0;
    } catch (e) {
      if (mine !== turn) return;
      $('error').textContent = e.message; $('error').hidden = false; $('count').textContent = 'No layout';
    }
  }

  new LandMap(host, data, { live: true });
  const soon = later(draw, 250);
  form.addEventListener('input', soon);
  form.addEventListener('click', (e) => {
    const step = e.target.closest('[data-by]');
    if (!step) return;
    const field = step.parentElement.querySelector('input');
    field.value = Math.min(+field.max, Math.max(+field.min, (number(field.value) ?? 0) + +step.dataset.by));
    soon();
  });
  draw();
})();
