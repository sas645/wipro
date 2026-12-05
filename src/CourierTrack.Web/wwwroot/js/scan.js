// Hub scan console: Ajax POST per scan, animated feedback, running feed.
(function () {
  'use strict';
  const form = document.getElementById('scan-form');
  if (!form) return;
  const input = form.querySelector('[name=AwbNumber]');
  const feed = document.getElementById('scan-feed');
  let count = 0;

  const pulse = cls => { form.classList.remove('scanning', 'ok', 'err'); void form.offsetWidth; form.classList.add('scanning', cls); };

  input.addEventListener('input', () => { input.value = input.value.toUpperCase().replace(/[^A-Z0-9]/g, ''); });

  form.addEventListener('submit', async e => {
    e.preventDefault();
    const awb = input.value.trim();
    if (!/^CT[0-9]{10}$/.test(awb)) { pulse('err'); window.ctToast('An AWB is CT followed by 10 digits.', true); return; }

    const btn = form.querySelector('button[type=submit]');
    btn.disabled = true;
    try {
      const res = await fetch(form.action, { method: 'POST', body: new FormData(form), headers: { 'X-Requested-With': 'XMLHttpRequest' } });
      const data = await res.json();
      if (!res.ok) { pulse('err'); window.ctToast(data.error || 'Scan was not recorded.', true); return; }

      pulse('ok');
      document.getElementById('feed-empty')?.remove();
      const li = document.createElement('li');
      li.className = 'new';
      li.innerHTML = '<div><a class="cell-awb"></a><div class="hint"></div></div><span class="pill"></span>';
      li.querySelector('a').textContent = data.awb;
      li.querySelector('a').href = '/track/' + data.awb;
      li.querySelector('.hint').textContent = data.hub + ' at ' + data.at;
      const pill = li.querySelector('.pill');
      pill.textContent = data.label;
      pill.classList.add(data.status === 'OutForDelivery' ? 'pill-live' : 'pill-info');
      feed.prepend(li);
      setTimeout(() => li.classList.add('settled'), 50);
      document.getElementById('scan-count').textContent = (++count) + (count === 1 ? ' scan' : ' scans');
      input.value = '';
      form.querySelector('[name=Remarks]').value = '';
    } catch {
      pulse('err'); window.ctToast('Network error, the scan was not recorded. Scan again.', true);
    } finally {
      btn.disabled = false;
      input.focus();
    }
  });
})();
