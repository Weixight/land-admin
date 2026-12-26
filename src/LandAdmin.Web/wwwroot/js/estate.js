// The estate map page: picking a plot opens it beside the map without losing where you had zoomed to.
(function () {
  const data = landData('land'), host = document.getElementById('map'), panel = document.getElementById('plot'), whole = document.getElementById('whole');
  const map = new LandMap(host, data, { live: true, onPick: open });

  function mark() {
    const chosen = panel.querySelector('[data-selected]');
    whole.hidden = !!chosen;
    if (map.svg) map.select(chosen ? chosen.dataset.together.split(' ') : []);
  }

  async function open(id) {
    if (map.svg) map.select([id]);
    const response = await fetch(`/estates/plots/${id}`, { headers: { 'X-Requested-With': 'fetch' } }).catch(() => null);
    if (!response || !response.ok || response.redirected) { location.search = `?plot=${id}`; return; }
    panel.innerHTML = await response.text();
    history.replaceState(null, '', `?plot=${id}`);
    mark();
  }

  document.addEventListener('click', (e) => {
    const row = e.target.closest('[data-plot]');
    if (row && row.tagName === 'BUTTON') open(row.dataset.plot);
    if (e.target.closest('[data-close]')) { panel.innerHTML = ''; history.replaceState(null, '', location.pathname); mark(); }
  });

  const legend = [...document.querySelectorAll('#legend button')];
  legend.forEach((button) => button.addEventListener('click', () => {
    const on = button.getAttribute('aria-pressed') !== 'true';
    legend.forEach((b) => b.setAttribute('aria-pressed', String(b === button && on)));
    if (map.svg) map.filter(on ? button.dataset.state : '');
  }));

  document.getElementById('find')?.addEventListener('input', (e) => {
    const wanted = e.target.value.trim().toLowerCase(), hit = data.plots.find((p) => p.label.toLowerCase() === wanted);
    if (hit) open(hit.id);
  });

  const size = document.getElementById('size'), units = [...document.querySelectorAll('#units button')];
  const per = { plots: +size.dataset.plot, acres: 4046.8564224, hectares: 10000 };
  const show = (unit) => { size.textContent = `${metres(+size.dataset.metres / per[unit], unit === 'plots' ? 0 : 1)} ${unit}`; };
  units.forEach((button) => button.addEventListener('click', () => { units.forEach((b) => b.setAttribute('aria-pressed', String(b === button))); show(button.dataset.unit); }));
  if (units.length) show('acres');
  mark();
})();
