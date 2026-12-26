// Shows the balance before and after while a payment is typed in.
(function () {
  const form = document.getElementById('pay'), about = document.getElementById('about');
  const show = (name, text) => { about.querySelector(`[data-show="${name}"]`).textContent = text; };
  function draw() {
    const chosen = form.elements.Allocation.selectedOptions[0].dataset, price = +chosen.price, paid = +chosen.paid;
    document.getElementById('other').hidden = form.elements.Who.value !== 'Other';
    document.getElementById('needed').textContent = ['Cash', 'Other'].includes(form.elements.Method.value) ? 'if there is one' : 'as on the slip or alert';
    about.hidden = !chosen.name;
    if (about.hidden) return;
    const after = price - paid - (number(form.elements.Amount.value) ?? 0);
    show('name', chosen.name); show('land', chosen.land); show('next', chosen.next);
    show('price', naira(price)); show('paid', naira(paid)); show('left', naira(Math.max(0, price - paid)));
    show('after', after < 0 ? `${naira(-after)} too much` : naira(after));
  }
  form.addEventListener('input', draw); form.addEventListener('change', draw); draw();
})();
