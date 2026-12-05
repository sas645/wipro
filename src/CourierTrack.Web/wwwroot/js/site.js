// CourierTrack – shared front-end behaviour. No inline scripts (strict CSP), everything wired via data-* attributes.
(function () {
  'use strict';

  const $$ = (sel, root = document) => Array.from(root.querySelectorAll(sel));
  const AWB = /^CT[0-9]{10}$/;

  // ---------- toasts ----------
  window.ctToast = function (message, isError) {
    const host = document.getElementById('toasts');
    if (!host) return;
    const el = document.createElement('div');
    el.className = 'toast' + (isError ? ' error' : '');
    el.setAttribute('role', isError ? 'alert' : 'status');
    el.innerHTML = '<svg class="ico" width="18" height="18" aria-hidden="true"><use href="#i-' + (isError ? 'alert' : 'check') + '"></use></svg><span></span>';
    el.querySelector('span').textContent = message;   // textContent = output encoding
    host.appendChild(el);
    autoclose(el);
  };
  function autoclose(el) {
    setTimeout(() => { el.classList.add('out'); setTimeout(() => el.remove(), 320); }, 4200);
  }
  $$('[data-autoclose]').forEach(autoclose);

  // ---------- mobile nav ----------
  $$('[data-nav-toggle]').forEach(btn => btn.addEventListener('click', () => {
    document.getElementById('shell')?.classList.toggle('nav-open');
  }));

  // ---------- quick track in top bar ----------
  $$('[data-quick-track]').forEach(form => form.addEventListener('submit', e => {
    e.preventDefault();
    const v = form.awb.value.trim().toUpperCase();
    if (!AWB.test(v)) { window.ctToast('An AWB is CT followed by 10 digits.', true); return; }
    window.location.href = '/track/' + v;
  }));

  // ---------- ITF barcode (same algorithm as the server-side <barcode> tag helper) ----------
  const ITF = ['nnwwn', 'wnnnw', 'nwnnw', 'wwnnn', 'nnwnw', 'wnwnn', 'nwwnn', 'nnnww', 'wnnwn', 'nwnwn'];
  window.ctBarcode = function (svg, value) {
    let digits = (value || '').replace(/\D/g, '');
    if (!digits) digits = '0000000000';
    if (digits.length % 2) digits += '0';
    const mods = [[1, 1], [0, 1], [1, 1], [0, 1]];
    for (let i = 0; i < digits.length; i += 2) {
      const b = ITF[+digits[i]], s = ITF[+digits[i + 1]];
      for (let k = 0; k < 5; k++) { mods.push([1, b[k] === 'w' ? 3 : 1]); mods.push([0, s[k] === 'w' ? 3 : 1]); }
    }
    mods.push([1, 3], [0, 1], [1, 1]);
    const total = mods.reduce((a, m) => a + m[1], 0);
    let x = 0, html = '', n = 0;
    mods.forEach(([bar, w]) => {
      if (bar) html += '<rect x="' + x + '" width="' + w + '" height="56" style="animation-delay:' + (n++ * 6) + 'ms"/>';
      x += w;
    });
    svg.setAttribute('viewBox', '0 0 ' + total + ' 56');
    svg.innerHTML = html;
  };

  // Live barcode on any waybill input (landing hero + tracking page)
  $$('[data-barcode-input]').forEach(input => {
    const svg = document.querySelector(input.dataset.barcodeInput);
    if (!svg) return;
    let last = '';
    const draw = () => {
      const d = input.value.replace(/\D/g, '').padEnd(10, '0').slice(0, 10);
      if (d !== last) { last = d; window.ctBarcode(svg, d); }
    };
    input.addEventListener('input', () => { input.value = input.value.toUpperCase().replace(/[^A-Z0-9]/g, ''); draw(); });
    draw();
  });

  // ---------- Ajax tracking ----------
  const trackForm = document.querySelector('[data-track-form]');
  if (trackForm) {
    const out = document.getElementById('track-result');
    const input = trackForm.querySelector('input[name=awb]');

    const lookup = async (awb, push) => {
      awb = awb.trim().toUpperCase();
      if (!AWB.test(awb)) { showError('An AWB is CT followed by 10 digits, for example CT4821930562.'); return; }
      out.innerHTML = '<div class="result"><div class="skeleton" style="height:180px"></div><div class="skeleton" style="height:260px;margin-top:1rem"></div></div>';
      try {
        const res = await fetch('/track/lookup?awb=' + encodeURIComponent(awb), { headers: { 'X-Requested-With': 'XMLHttpRequest' } });
        if (!res.ok) {
          const body = await res.json().catch(() => ({}));
          showError(body.error || 'Tracking is unavailable right now. Try again in a minute.');
          return;
        }
        out.innerHTML = await res.text();
        hydrate(out);
        if (push) history.pushState({ awb }, '', '/track/' + awb);
      } catch {
        showError('You appear to be offline. Check your connection and try again.');
      }
    };

    const showError = msg => {
      out.innerHTML = '<div class="result result-enter"><div class="notice notice-bad"><svg class="ico" width="18" height="18"><use href="#i-alert"></use></svg><span></span></div></div>';
      out.querySelector('.notice span').textContent = msg;
    };

    trackForm.addEventListener('submit', e => { e.preventDefault(); lookup(input.value, true); });
    $$('[data-awb-chip]').forEach(c => c.addEventListener('click', e => {
      e.preventDefault(); input.value = c.dataset.awbChip; input.dispatchEvent(new Event('input')); lookup(c.dataset.awbChip, true);
    }));
    window.addEventListener('popstate', e => { if (e.state?.awb) { input.value = e.state.awb; lookup(e.state.awb, false); } });
    hydrate(out);
  }

  // Animate progress + barcode once a result is in the DOM
  function hydrate(root) {
    $$('.progress i[data-p]', root).forEach(i => requestAnimationFrame(() => requestAnimationFrame(() => i.style.setProperty('--p', i.dataset.p + '%'))));
    $$('svg[data-barcode]', root).forEach(svg => window.ctBarcode(svg, svg.dataset.barcode));
    $$('.timeline li', root).forEach((li, i) => li.style.setProperty('--i', i));
  }
  window.ctHydrate = hydrate;
  hydrate(document);

  // ---------- count-up for KPI numbers ----------
  const counters = $$('[data-count]');
  if (counters.length && !matchMedia('(prefers-reduced-motion: reduce)').matches) {
    counters.forEach(el => {
      const target = parseFloat(el.dataset.count);
      const money = el.dataset.money !== undefined;
      const start = performance.now(), dur = 900;
      const fmt = v => money ? '₹' + Math.round(v).toLocaleString('en-IN') : Math.round(v).toLocaleString('en-IN');
      const tick = now => {
        const t = Math.min(1, (now - start) / dur);
        el.textContent = fmt(target * (1 - Math.pow(1 - t, 3)));
        if (t < 1) requestAnimationFrame(tick);
      };
      requestAnimationFrame(tick);
    });
  }

  // ---------- Ajax filter for tables (hub inventory) ----------
  const filter = document.querySelector('[data-ajax-filter]');
  if (filter) {
    const target = document.querySelector(filter.dataset.ajaxFilter);
    let timer;
    const run = () => {
      clearTimeout(timer);
      timer = setTimeout(async () => {
        const qs = new URLSearchParams(new FormData(filter)).toString();
        target.style.opacity = .5;
        const res = await fetch(filter.action + '?' + qs, { headers: { 'X-Requested-With': 'XMLHttpRequest' } });
        target.innerHTML = await res.text();
        target.style.opacity = 1;
        history.replaceState(null, '', '?' + qs);
      }, 250);
    };
    filter.addEventListener('input', run);
    filter.addEventListener('change', run);
    filter.addEventListener('submit', e => { e.preventDefault(); run(); });
  }

  // ---------- demo login buttons ----------
  $$('[data-demo-login]').forEach(b => b.addEventListener('click', () => {
    const form = b.closest('form');
    form.querySelector('[name=Email]').value = b.dataset.demoLogin;
    form.querySelector('[name=Password]').value = b.dataset.pw;
    form.requestSubmit();
  }));

  // ---------- confirm dangerous actions ----------
  $$('form[data-confirm]').forEach(f => f.addEventListener('submit', e => { if (!confirm(f.dataset.confirm)) e.preventDefault(); }));
})();
