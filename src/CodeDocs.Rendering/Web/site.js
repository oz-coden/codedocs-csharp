(() => {
  'use strict';
  const $ = (s, node = document) => node.querySelector(s);
  const all = (s, node = document) => [...node.querySelectorAll(s)];
  const root = document.documentElement, config = root.dataset;
  const make = (tag, text, parent) => {
    const node = document.createElement(tag);
    node.textContent = text;
    if (parent) parent.append(node);
    return node;
  };
  const load = name => new Promise((resolve, reject) => {
    const script = document.createElement('script');
    script.src = config.root + 'assets/' + name + '.js';
    script.onload = resolve;
    script.onerror = () => reject(new Error('Could not load ' + name));
    document.head.append(script);
  });
  let timer;
  function notify(text) {
    const toast = $('.toast');
    toast.textContent = text;
    toast.hidden = false;
    clearTimeout(timer);
    timer = setTimeout(() => toast.hidden = true, 2400);
  }
  window.CodeDocs = { $, all, make, load, notify, pref, press, prefix: config.root };
  root.classList.add('on');

  function pref(key, value) {
    try {
      const id = 'codedocs.' + config.key + '.' + key;
      if (value === undefined) return localStorage.getItem(id);
      if (value === null) localStorage.removeItem(id);
      else localStorage.setItem(id, value);
    } catch { /* Storage is optional for local documentation. */ }
  }
  function press(selected) {
    for (const button of all('button', selected.parentElement))
      button.setAttribute('aria-pressed', String(button === selected));
  }
})();
