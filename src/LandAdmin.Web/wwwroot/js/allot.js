// The four steps of allotting land. It is one form, so nothing is kept anywhere until the last button is pressed.
(function () {
  const form = document.getElementById('allot'), field = form.elements, $ = (id) => document.getElementById(id);
  const boxes = [...document.querySelectorAll('#plots input')], who = $('who'), slide = $('slide');
  const metresIn = { Acre: 4046.8564224, Hectare: 10000, SquareMetre: 1 };
  const map = new LandMap($('map'), landData('land'), { live: true, onPick: toggle });
  let step = +form.dataset.step, open = null, turn = 0, ready = true;

  const show = (name, text) => document.querySelectorAll(`[data-show="${name}"]`).forEach((n) => { n.textContent = text; });
  const by = () => field.By.value;
  const chosen = () => boxes.filter((b) => b.checked);
  const say = (text) => { $('error').textContent = text; $('error').hidden = !text; };
  const sizeText = (m) => m >= 4046.86 ? `${metres(m / 4046.8564224, 1)} acres (${metres(m / 10000, 1)} ha)` : `${metres(m)} m²`;

  function toggle(id) {
    const box = boxes.find((b) => b.value === id);
    if (step !== 1 || by() !== 'Plots' || !box) return;
    box.checked = !box.checked;
    say(''); draw();
  }

  function draw() {
    const area = by() === 'Area';
    document.querySelectorAll('[data-by]').forEach((b) => b.setAttribute('aria-pressed', String(b.dataset.by === by())));
    document.querySelectorAll('[data-when]').forEach((n) => { n.hidden = n.dataset.when !== by(); });
    if (area) { boxes.forEach((b) => { b.checked = false; }); if (map.svg) map.select([]); return cut(); }
    if (map.svg) { map.draft(null); map.select(chosen().map((b) => b.value), true); }
    const picked = chosen(), names = picked.map((b) => b.dataset.label), word = picked.length && picked.every((b) => b.dataset.farm) ? 'Parcel' : 'Plot';
    show('land', !picked.length ? 'Nothing yet' : `${word}${picked.length > 1 ? 's' : ''} ${names.length > 8 ? names.slice(0, 8).join(', ') + ` and ${names.length - 8} more` : names.join(', ')}`);
    show('size', picked.length ? sizeText(picked.reduce((sum, b) => sum + +b.dataset.metres, 0)) : '');
  }

  async function cut() {
    const mine = ++turn, unit = field.Unit.value, wanted = number(field.Quantity.value);
    ready = false;
    try {
      if (open === null) open = (await sendJson(form.dataset.cut, { quantity: 100, unit: 'SquareMetre' })).openSquareMetres;
      const most = open / metresIn[unit];
      slide.max = Math.max(1, Math.floor(most)); slide.value = wanted ?? 1;
      if (!wanted || wanted <= 0) { map.draft(null); show('land', 'Nothing yet'); show('size', `${metres(most, 1)} ${field.Unit.selectedOptions[0].text.toLowerCase()} can be cut in one piece`); return; }
      const piece = await sendJson(form.dataset.cut, { quantity: wanted, unit });
      if (mine !== turn) return;
      map.draft(pairs(piece.corners));
      show('land', `${metres(wanted, wanted % 1 ? 2 : 0)} ${field.Unit.selectedOptions[0].text.toLowerCase()}${field.UsedFor.value.trim() ? ' for ' + field.UsedFor.value.trim() : ''}`);
      show('size', `${sizeText(piece.squareMetres)}. ${sizeText(piece.openSquareMetres - piece.squareMetres)} stays open beside it.`);
      say(''); ready = true;
    } catch (e) { if (mine === turn) { map.draft(null); show('land', 'Nothing yet'); show('size', ''); say(e.message); } }
  }

  function money() {
    const price = number(field.Price.value) ?? 0, monthly = field.Pay.value === 'Monthly', first = number(field.FirstPayment.value) ?? 0, months = number(field.Months.value) ?? 0;
    $('monthly').hidden = !monthly;
    const then = !price || !monthly || months < 1 ? '' : `${naira(first)} first, then ${months} monthly ${months === 1 ? 'payment' : 'payments'} of ${naira(Math.round((price - first) / months * 100) / 100)}`;
    $('then').textContent = then; $('then').hidden = !then;
    show('price', naira(price)); show('plan', monthly ? then : 'All at once');
    show('who', who.value ? who.selectedOptions[0].text : field.Name.value.trim());
    $('new').hidden = !!who.value;
    commission(price);
  }

  /** The realtor's usual rate is offered as soon as they are chosen, and can be changed for this sale. */
  function commission(price) {
    const realtor = field.RealtorId;
    if (!realtor) return;
    if (realtor.dataset.was !== undefined && realtor.dataset.was !== realtor.value || (realtor.value && !field.CommissionRate.value && realtor.dataset.was === undefined)) field.CommissionRate.value = realtor.selectedOptions[0].dataset.rate ?? '';
    realtor.dataset.was = realtor.value;
    $('cut').hidden = $('through').hidden = !realtor.value;
    const rate = number(field.CommissionRate.value) ?? number(realtor.selectedOptions[0].dataset.rate) ?? 0;
    show('realtor', realtor.value ? `${realtor.selectedOptions[0].text.split(',')[0]}, ${rate}%, up to ${naira(Math.round(price * rate) / 100)}` : '');
  }

  /** Why a step can't be left yet. */
  function problem(n) {
    if (n === 1 && by() === 'Plots' && !chosen().length) return 'Choose at least one available plot.';
    if (n === 1 && by() === 'Area' && !ready) return 'Enter how much land this subscriber takes.';
    if (n === 2 && !who.value && !field.Name.value.trim()) return 'Enter the subscriber’s name.';
    if (n === 2 && !who.value && !field.Phone.value.trim()) return 'Enter the subscriber’s phone number.';
    if (n !== 3) return '';
    const price = number(field.Price.value), first = number(field.FirstPayment.value);
    if (!(price > 0)) return 'Enter the agreed price.';
    const rate = field.RealtorId?.value ? number(field.CommissionRate.value) ?? 0 : 0;
    if (rate < 0 || rate > 100) return 'Enter the commission as a percentage from 0 to 100.';
    if (field.Pay.value !== 'Monthly') return '';
    if (first === null || first < 0) return 'Enter the first payment. It can be zero.';
    if (first >= price) return 'The first payment must be less than the agreed price.';
    return number(field.Months.value) >= 1 ? '' : 'Enter how many monthly payments there will be.';
  }

  function go(to) {
    for (let n = 1; n < to; n++) { const why = problem(n); if (why) { turnTo(n); say(why); return; } }
    turnTo(to); say('');
  }

  function turnTo(n) {
    step = n;
    document.querySelectorAll('[data-page]').forEach((p) => { p.hidden = +p.dataset.page !== n; });
    document.querySelectorAll('#steps button').forEach((b) => { b.classList.toggle('done', +b.dataset.step <= n); b.toggleAttribute('aria-current', +b.dataset.step === n); });
    $('back').hidden = n === 1;
    $('next').textContent = ['Next: subscriber', 'Next: price', 'Next: confirm', field.AllotNow.value === 'true' ? 'Allot this land' : 'Reserve this land'][n - 1];
    money();
  }

  $('steps').addEventListener('click', (e) => { const b = e.target.closest('button'); if (b) go(+b.dataset.step); });
  $('back').addEventListener('click', () => turnTo(step - 1));
  form.addEventListener('submit', (e) => { if (step < 4) { e.preventDefault(); go(step + 1); } }, true);
  form.addEventListener('click', (e) => { const b = e.target.closest('[data-by]'); if (b) { field.By.value = b.dataset.by; say(''); draw(); } });
  const soon = later(cut, 250);
  slide.addEventListener('input', () => { field.Quantity.value = slide.value; soon(); });
  form.addEventListener('input', (e) => { say(''); if (['Quantity', 'Unit', 'UsedFor'].includes(e.target.name)) { ready = false; soon(); } money(); });
  form.addEventListener('change', () => { if (step === 4) turnTo(4); });
  $('loose')?.addEventListener('change', (e) => { if (e.target.value) toggle(e.target.value); e.target.value = ''; });
  if (by() === 'Plots' && !boxes.length && !document.querySelector('[data-by="Area"]').disabled) field.By.value = 'Area';
  const said = $('error').textContent;
  draw(); turnTo(step); if (said) say(said);
})();
