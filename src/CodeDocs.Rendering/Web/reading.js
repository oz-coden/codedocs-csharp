(() => {
  'use strict';
  const { $, all, pref, press, notify } = window.CodeDocs;
  const root = document.documentElement, config = root.dataset;
  const defaults = { ...config, previews: 'yes' };
  const system = matchMedia('(prefers-color-scheme: dark)');
  function apply(key, value) {
    const control = $('#' + key);
    if (!control) return;
    if (control.type === 'checkbox') control.checked = value === 'yes';
    else {
      control.value = value;
      if (!control.value) control.value = defaults[key];
      value = control.value;
    }
    if (key === 'width') root.style.setProperty('--side', value + 'px');
    if (key === 'theme' && value === 'system') value = system.matches ? 'dark' : 'light';
    if (key === 'density') press($('[data-d="' + value + '"]'));
    config[key] = value;
  }
  const settings = ['density', 'theme', 'width', 'wrap', 'previews'];
  for (const key of settings) {
    const control = $('#' + key);
    if (!control) continue;
    apply(key, pref(key) ?? defaults[key]);
    control.oninput = () => {
      const value = control.type === 'checkbox' ? (control.checked ? 'yes' : 'no') : control.value;
      apply(key, value);
      pref(key, value);
    };
  }
  system.onchange = () => apply('theme', $('#theme').value);
  for (const button of all('[data-d]')) button.onclick = () => {
    const anchor = document.elementFromPoint(innerWidth * .65, $('header').offsetHeight + 35)?.closest('tr,article');
    const top = anchor?.getBoundingClientRect().top;
    $('#density').value = button.dataset.d;
    $('#density').oninput();
    if (anchor) scrollBy(0, anchor.getBoundingClientRect().top - top);
  };
  $('#reset').onclick = () => {
    for (const key of settings) { pref(key, null); apply(key, defaults[key]); }
    notify('Reading settings reset');
  };
  document.addEventListener('click', e => {
    for (const d of all('header details[open]'))
      if (!d.contains(e.target) || e.target.closest('a')) d.open = false;
  });
})();
