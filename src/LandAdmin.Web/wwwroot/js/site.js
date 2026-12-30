// Small things every page shares.
(function () {
  const token = () => document.querySelector('input[name="__RequestVerificationToken"]')?.value ?? '';

  /** Sends JSON to this site and returns the answer. A refusal throws an Error with words meant for the person. */
  window.sendJson = async function (url, body) {
    let response;
    try {
      response = await fetch(url, { method: 'POST', headers: { 'Content-Type': 'application/json', Accept: 'application/json', RequestVerificationToken: token() }, body: JSON.stringify(body) });
    } catch (e) { if (e.name === 'AbortError') throw e; throw new Error('No connection. Check it and try again.'); }
    if (response.redirected || response.status === 401) { location.reload(); throw new Error('Sign in again to continue.'); }
    const answer = await response.json().catch(() => ({}));
    if (!response.ok) throw new Error(answer.message || 'Something went wrong. Please try again.');
    return answer;
  };

  window.number = (text) => { const n = parseFloat(String(text ?? '').replace(/[^\d.\-]/g, '')); return Number.isFinite(n) ? n : null; };
  window.naira = (n) => '₦' + n.toLocaleString('en-NG', { maximumFractionDigits: 2 });
  window.metres = (n, digits = 0) => n.toLocaleString('en-NG', { minimumFractionDigits: digits, maximumFractionDigits: digits });
  window.later = (run, wait) => { let timer; return (...args) => { clearTimeout(timer); timer = setTimeout(() => run(...args), wait); }; };

  // Thousands separators in money fields.
  document.addEventListener('focusout', (e) => {
    if (!e.target.matches?.('[data-money]')) return;
    const n = window.number(e.target.value);
    if (n !== null) e.target.value = n.toLocaleString('en-NG', { maximumFractionDigits: 2 });
  });
  // Choosing something else empties a field that was about the last choice.
  document.addEventListener('change', (e) => { const about = e.target.dataset?.clears; if (about) e.target.form.elements[about].value = ''; });
  // One press sends a form once.
  document.addEventListener('submit', (e) => {
    if (e.defaultPrevented) return;
    if (e.target.dataset.sent) { e.preventDefault(); return; }
    e.target.dataset.sent = '1';
  });
  window.addEventListener('pageshow', () => document.querySelectorAll('form[data-sent]').forEach((f) => delete f.dataset.sent));
  /** Gets a part of a page. Null when there is nothing to show, such as when the person has to sign in again. */
  async function part(url) {
    const response = await fetch(url, { headers: { 'X-Requested-With': 'fetch' } }).catch(() => null);
    return response && response.ok && !response.redirected ? response.text() : null;
  }

  // The search box shows what it finds as you type. Enter opens the same results on their own page.
  const finder = document.querySelector('.finder');
  if (finder) {
    const box = finder.querySelector('input'), hits = finder.querySelector('.hits');
    let turn = 0;
    const look = window.later(async () => {
      const mine = ++turn, text = box.value.trim();
      if (text.length < 2) { hits.hidden = true; return; }
      const html = await part(`${finder.action}?q=${encodeURIComponent(text)}`);
      if (mine !== turn || html === null) return;
      hits.innerHTML = html; hits.hidden = false;
    }, 200);
    box.addEventListener('input', look);
    box.addEventListener('focus', () => { if (hits.innerHTML && box.value.trim().length > 1) hits.hidden = false; });
    document.addEventListener('click', (e) => { if (!finder.contains(e.target)) hits.hidden = true; });
    finder.addEventListener('keydown', (e) => {
      if (e.key === 'Escape') { hits.hidden = true; return; }
      if (hits.hidden || !['ArrowDown', 'ArrowUp'].includes(e.key)) return;
      const stops = [box, ...hits.querySelectorAll('a')], to = stops.indexOf(document.activeElement) + (e.key === 'ArrowDown' ? 1 : -1);
      e.preventDefault(); stops[Math.min(stops.length - 1, Math.max(0, to))].focus();
    });
  }

  // Details that are only fetched when they are opened.
  document.addEventListener('toggle', async (e) => {
    const box = e.target;
    if (!box.open || !box.dataset?.load) return;
    const url = box.dataset.load; delete box.dataset.load;
    box.lastElementChild.innerHTML = await part(url) ?? 'This could not be loaded. Refresh the page and try again.';
  }, true);

  const menu = document.getElementById('menu'), over = document.getElementById('over');
  function turnMenu(on) {
    document.body.classList.toggle('nav-open', on);
    (on ? menu.querySelector('.close-menu') : document.querySelector('.open-menu')).focus();
  }
  document.addEventListener('keydown', (e) => {
    if (e.key !== 'Escape') return;
    if (document.body.classList.contains('nav-open')) turnMenu(false);
    document.querySelectorAll('details.menu[open]').forEach((d) => { d.open = false; d.querySelector('summary').focus(); });
  });
  document.querySelectorAll('img[data-hide-broken]').forEach((i) => { const hide = () => { i.hidden = true; }; if (i.complete && !i.naturalWidth) hide(); else i.addEventListener('error', hide); });

  document.addEventListener('click', async (e) => {
    const link = e.target.closest('a[data-over]');
    if (link && over && !e.ctrlKey && !e.metaKey) {
      e.preventDefault();
      const html = await part(link.href);
      if (html === null) { location.href = link.href; return; }
      over.innerHTML = html; over.showModal();
    }
    if (e.target === over || e.target.closest('[data-shut]')) { if (over.open) over.close(); else history.back(); }
    if (e.target.closest('[data-menu]')) turnMenu(!document.body.classList.contains('nav-open'));
    const bar = e.target.closest('.chart button');
    if (bar) {
      const chart = bar.closest('.chart-of');
      chart.querySelectorAll('.chart button').forEach((b) => b.setAttribute('aria-pressed', String(b === bar)));
      chart.querySelector('[data-chart-sum]').textContent = bar.dataset.sum; chart.querySelector('[data-chart-month]').textContent = bar.dataset.month;
    }
    const copy = e.target.closest('[data-copy]');
    if (copy) {
      const from = document.getElementById(copy.dataset.copy);
      from.select();
      const done = await navigator.clipboard?.writeText(from.value).then(() => true, () => false);
      copy.textContent = done || document.execCommand('copy') ? 'Copied' : 'Press Ctrl and C to copy';
    }
    document.querySelectorAll('details.menu[open]').forEach((d) => { if (!d.contains(e.target)) d.open = false; });
    if (e.target.closest('[data-print]')) window.print();
  });
})();
