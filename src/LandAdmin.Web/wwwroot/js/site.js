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
  // One press sends a form once.
  document.addEventListener('submit', (e) => {
    if (e.defaultPrevented) return;
    if (e.target.dataset.sent) { e.preventDefault(); return; }
    e.target.dataset.sent = '1';
  });
  window.addEventListener('pageshow', () => document.querySelectorAll('form[data-sent]').forEach((f) => delete f.dataset.sent));
  document.addEventListener('click', (e) => {
    document.querySelectorAll('details.menu[open]').forEach((d) => { if (!d.contains(e.target)) d.open = false; });
    if (e.target.closest('[data-print]')) window.print();
  });
})();
