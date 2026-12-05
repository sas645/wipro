// Booking form: dynamic parcel rows + live Ajax price quote.
(function () {
  'use strict';
  const form = document.getElementById('book-form');
  if (!form) return;

  const parcels = document.getElementById('parcels');
  const tpl = document.getElementById('parcel-template');
  const token = form.querySelector('input[name=__RequestVerificationToken]')?.value;
  const inr = v => '₹' + Number(v).toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  const set = (id, v) => { document.getElementById(id).textContent = v; };

  function reindex() {
    parcels.querySelectorAll('[data-parcel]').forEach((row, i) => {
      row.querySelectorAll('[name]').forEach(el => { el.name = el.name.replace(/Parcels\[\d+\]/, 'Parcels[' + i + ']'); el.id = el.name.replace(/[\[\].]/g, '_'); });
      row.querySelectorAll('[data-valmsg-for]').forEach(el => el.setAttribute('data-valmsg-for', el.getAttribute('data-valmsg-for').replace(/Parcels\[\d+\]/, 'Parcels[' + i + ']')));
      row.querySelector('[data-remove-parcel]').hidden = parcels.children.length === 1;
    });
    if (window.jQuery?.validator) {
      const $f = window.jQuery(form);
      $f.removeData('validator').removeData('unobtrusiveValidation');
      window.jQuery.validator.unobtrusive.parse(form);
    }
  }

  document.getElementById('add-parcel').addEventListener('click', () => {
    if (parcels.children.length >= 10) { window.ctToast('A shipment can have up to 10 parcels.', true); return; }
    parcels.insertAdjacentHTML('beforeend', tpl.innerHTML.replaceAll('__i__', parcels.children.length));
    reindex(); quote();
    parcels.lastElementChild.querySelector('input').focus();
  });

  parcels.addEventListener('click', e => {
    const btn = e.target.closest('[data-remove-parcel]');
    if (!btn) return;
    btn.closest('[data-parcel]').remove();
    reindex(); quote();
  });

  function payload() {
    const fd = new FormData(form);
    const rows = [...parcels.querySelectorAll('[data-parcel]')].map(r => {
      const v = n => parseFloat(r.querySelector('[name$="' + n + '"]').value) || 0;
      return { description: r.querySelector('[name$="Description"]').value, weightKg: v('WeightKg'), lengthCm: v('LengthCm'), widthCm: v('WidthCm'), heightCm: v('HeightCm') };
    });
    return {
      senderPincode: fd.get('SenderPincode') || '', receiverPincode: fd.get('ReceiverPincode') || '',
      serviceLevel: parseInt(fd.get('ServiceLevel'), 10) || 1,
      declaredValue: parseFloat(fd.get('DeclaredValue')) || 0,
      isInsured: form.querySelector('#IsInsured').checked,
      parcels: rows
    };
  }

  let timer, lastTotal = null;
  function quote() {
    clearTimeout(timer);
    timer = setTimeout(async () => {
      const body = payload();
      const err = document.getElementById('q-error');
      if (body.senderPincode.length !== 6 || body.receiverPincode.length !== 6) { set('q-zone', 'Enter both pincodes'); return; }
      try {
        const res = await fetch(form.dataset.quoteUrl, {
          method: 'POST',
          headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': token, 'X-Requested-With': 'XMLHttpRequest' },
          body: JSON.stringify(body)
        });
        const data = await res.json();
        if (!data.ready) { err.hidden = !data.error; err.textContent = data.error || ''; return; }
        err.hidden = true;
        const q = data.quote;
        set('q-zone', q.zone + ' zone');
        set('q-weight', q.chargeableWeightKg.toFixed(2) + ' kg');
        set('q-base', inr(q.baseCharge));
        set('q-extra', inr(q.weightCharge));
        set('q-ins', q.insuranceCharge ? inr(q.insuranceCharge) : 'Not added');
        set('q-fuel', inr(q.fuelSurcharge));
        set('q-gst', inr(q.gst));
        const total = document.getElementById('q-total');
        total.textContent = inr(q.total);
        if (lastTotal !== null && lastTotal !== q.total) { total.classList.remove('bump'); void total.offsetWidth; total.classList.add('bump'); }
        lastTotal = q.total;
        set('q-eta', q.estimatedDays === 0 ? 'Delivered today if picked up before 2pm.' : 'Usually delivered ' + q.estimatedDays + ' day' + (q.estimatedDays > 1 ? 's' : '') + ' after pickup.');
      } catch { /* network blip: keep last quote */ }
    }, 300);
  }

  form.addEventListener('input', e => { if (e.target.matches('[data-quote]')) quote(); });
  form.addEventListener('change', e => { if (e.target.matches('[data-quote]')) quote(); });
  reindex();
  quote();
})();
