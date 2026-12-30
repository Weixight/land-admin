// Adds up a payout while its amounts are typed in.
(function () {
  const form = document.getElementById('payout'), total = document.getElementById('total');
  const draw = () => { total.textContent = naira([...form.querySelectorAll('[data-money]')].reduce((sum, box) => sum + (number(box.value) ?? 0), 0)); };
  form.addEventListener('input', draw); draw();
})();
