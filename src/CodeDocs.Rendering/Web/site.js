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
  window.CodeDocs = { $, all, make, load, notify, prefix: config.root };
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

  const side = $('aside'), toggle = $('.sidebtn'), mobile = matchMedia('(max-width:860px)');
  function sidebar(open) {
    side.hidden = !open;
    toggle.setAttribute('aria-expanded', String(open));
    $('.shade').hidden = !(open && mobile.matches);
    $('main').inert = open && mobile.matches;
  }
  toggle.onclick = () => {
    sidebar(side.hidden);
    if (!mobile.matches) pref('sidebar', String(!side.hidden));
    else if (!side.hidden) $('input', side).focus();
  };
  $('.shade').onclick = () => sidebar(false);
  mobile.onchange = () => sidebar(!mobile.matches && pref('sidebar') !== 'false');
  mobile.onchange();

  const toc = $('#contents'), explorer = $('#explorer'), find = $('input', side);
  const headings = all('main h1,main h2,main article');
  const byId = new Map();
  headings.forEach((h, i) => {
    if (!h.id) h.id = 'section-' + i;
    const label = h.matches('article') ? $('h3 a', h).textContent : h.textContent;
    const link = make('a', label, toc);
    link.title = label;
    link.href = '#' + h.id;
    if (!h.matches('article')) link.className = 'toplink';
    byId.set(h.id, link);
  });
  let active, pending = false, visibleHeadings = headings;
  function highlight() {
    pending = false;
    const edge = $('header').offsetHeight + 48;
    // Only measure the headings needed for a binary search on scroll.
    let lo = 0, hi = visibleHeadings.length;
    while (lo < hi) {
      const mid = (lo + hi) >>> 1;
      if (visibleHeadings[mid].getBoundingClientRect().top > edge) hi = mid;
      else lo = mid + 1;
    }
    const next = byId.get(visibleHeadings[Math.max(0,lo-1)]?.id);
    if (next === active) return;
    active?.removeAttribute('aria-current');
    next?.setAttribute('aria-current', 'location');
    active = next;
  }
  addEventListener('scroll', () => {
    if (!pending) requestAnimationFrame(highlight);
    pending = true;
  }, { passive: true });

  function leaf(item, parent) {
    const a = make('a', item.name, parent);
    a.href = config.root + item.url;
    a.title = item.name;
    if (a.pathname === location.pathname) a.setAttribute('aria-current', 'page');
    return a;
  }
  function branch(item, parent) {
    const d = make('details', '', parent);
    const summary = make('summary', '', d);
    leaf(item, summary);
    const key = 'branch.' + item.url;
    d.open = pref(key) === 'true';
    d.ontoggle = () => { if (!find.value) pref(key, String(d.open)); };
    return d;
  }
  let tree;
  function buildTree() {
    for (const p of window.CodeDocsTree) {
      const project = branch(p, explorer);
      for (const g of p.groups) {
        const group = branch(g, project);
        for (const t of g.items) leaf(t, group);
        if ($('[aria-current]',group)) group.open = project.open = true;
      }
    }
    filterNav();
  }
  const terms = ['', ''];
  function filterNav() {
    const nav = toc.hidden ? explorer : toc;
    const term = find.value.trim().toLowerCase();
    terms[Number(toc.hidden)] = find.value;
    for (const link of all('a',nav)) {
      link.hidden = !link.textContent.toLowerCase().includes(term);
      if (link.parentElement.matches('summary')) link.hidden = false;
    }
    for (const d of all('details',nav).reverse()) {
      const match = d.firstElementChild.textContent.toLowerCase().includes(term);
      d.hidden = !match && !d.querySelector(':scope > a:not([hidden]),:scope > details:not([hidden])');
      if (term) d.open = !d.hidden;
      else d.open = pref('branch.' + $('a',d).getAttribute('href').slice(config.root.length)) === 'true' || !!$('[aria-current]',d);
    }
  }
  find.oninput = filterNav;
  const tabs = all('.switch button');
  function selectNav(i) {
    press(tabs[i]);
    pref('nav', String(i));
    toc.hidden = !!i;
    explorer.hidden = !i;
    find.placeholder = i ? 'Filter explorer   .' : 'Filter contents   .';
    find.value = terms[i];
    if (i && !tree) tree = load('explorer').then(buildTree).catch(e => notify(e.message));
    filterNav();
  }
  tabs.forEach((b,i) => b.onclick = () => selectNav(i));
  selectNav(pref('nav') === '1' ? 1 : 0);
  side.addEventListener('click', e => { if (mobile.matches && e.target.closest('a')) sidebar(false); });

  function setupFilter() {
    const box = $('#filter');
    if (!box) return () => {};
    const rows = all('.catalog tr[data-category]');
    const sections = all('.details');
    const groups = new Map([['All', rows.length]]);
    for (const r of rows) groups.set(r.dataset.category,(groups.get(r.dataset.category) || 0) + 1);
    let category = 'All';
    for (const [key,count] of groups) {
      const button = make('button', key, $('.tabs'));
      make('span', String(count), button);
      button.setAttribute('aria-pressed', String(key === 'All'));
      button.onclick = () => { category = key; press(button); update(); };
    }
    const inputs = [];
    function facet(label, choices, test, force = false) {
      if (choices.size < (force ? 1 : 2)) return;
      const select = make('select', '', $('.facets'));
      select.setAttribute('aria-label', label);
      select.add(new Option(label,''));
      for (const [value, text] of choices) select.add(new Option(text,value));
      select.onchange = () => update();
      inputs.push({select,test});
      return select;
    }
    let project;
    if ($('#criteria')) {
      const values = fn => new Map(rows.map(r => [fn(r),fn(r)]));
      const flags = r => r.dataset.flags.split(' ');
      const invocation = r => flags(r).includes('static') ? 'Static' : 'Instance';
      facet('Invocation',values(invocation),(r,v) => invocation(r) === v);
      facet('Visibility',values(r => r.dataset.access),(r,v) => r.dataset.access === v);
      for (const flag of ['abstract','virtual','override','sealed','async']) {
        if (rows.some(r => flags(r).includes(flag)))
          facet(flag,new Map([['yes',flag],['no','Not '+flag]]),(r,v) => flags(r).includes(flag) === (v === 'yes'));
      }
      facet('Deprecation',new Map([['True','Obsolete'],['False','Not obsolete']]),(r,v) => r.dataset.obsolete === v);
      const files = new Map(rows.map(r => [r,JSON.parse(r.dataset.files)]));
      facet('Declared in',new Map([...files.values()].flat().map(f => [f,f])),(r,v) => files.get(r).includes(v));
    } else {
      project = facet('All projects',new Map(rows.map(r => [r.dataset.project,r.dataset.label])),(r,v) => r.dataset.project === v,true);
    }
    const reset = make('button','Reset',$('.facets'));
    reset.onclick = () => {
      inputs.forEach(({select}) => select.value = '');
      box.value = '';
      $('.tabs button').click();
    };
    function update(target) {
      const q = box.value.trim().toLowerCase();
      let count = 0, extra = false;
      for (const row of rows) {
        const hit = (category === 'All' || category === row.dataset.category)
          && inputs.every(({select,test}) => !select.value || test(row,select.value))
          && (!q || row.textContent.toLowerCase().includes(q));
        const show = hit || (!!target && target === row.dataset.target);
        if (hit) count++;
        else if (show) extra = true;
        row.hidden = !show;
        if (row.dataset.target) document.getElementById(row.dataset.target).hidden = !show;
      }
      for (const s of sections) s.hidden = !$('article:not([hidden])',s);
      visibleHeadings = headings.filter(h => !h.closest('[hidden]'));
      $('.status').textContent = count === rows.length ? '' : count + ' / ' + rows.length + ' matches' + (extra ? ' + linked member' : '');
      highlight();
    }
    box.oninput = () => update();
    return id => {
      if (project && (id.startsWith('p-') || !id)) project.value = id.slice(2);
      update(id);
    };
  }
  const reveal = setupFilter();
  function navigate() {
    const id = location.hash.slice(1);
    reveal(id);
    const dest = document.getElementById(id);
    if (dest) {
      dest.scrollIntoView();
      if (dest.matches('article') && document.activeElement?.closest('aside,.members'))
        $('h3 a',dest).focus({preventScroll:true});
    }
    highlight();
  }
  addEventListener('hashchange',navigate);
  document.addEventListener('click',e => {
    const a = e.target.closest('a');
    if (a && a.href === location.href && a.hash) navigate();
  });
  function copyButton(parent, get, label) {
    const b = make('button', '', parent);
    b.className = 'copy';
    b.title = label;
    b.setAttribute('aria-label', label);
    b.innerHTML = '<svg viewBox="0 0 24 24" aria-hidden="true"><rect x="8" y="8" width="12" height="13" rx="2"/><path d="M15 5V4a1 1 0 0 0-1-1H5a2 2 0 0 0-2 2v9a1 1 0 0 0 1 1h1"/></svg>';
    b.onclick = async () => {
      const text = get();
      try { await navigator.clipboard.writeText(text); notify('Copied'); }
      catch { prompt(label,text); }
    };
  }
  for (const pre of all('pre')) {
    const shell = make('div','');
    shell.className = 'snippet';
    pre.replaceWith(shell);
    shell.append(pre);
    copyButton(shell, () => pre.textContent, 'Copy code');
  }
  for (const heading of headings)
    copyButton(heading.matches('article') ? $('h3',heading) : heading,
      () => new URL('#' + heading.id,location.href).href, 'Copy link');
  navigate();
  const hex = $('#hex');
  if (hex) hex.onchange = () => {
    for (const code of all('[data-hex]')) {
      code.dataset.dec ??= code.textContent;
      code.textContent = hex.checked ? code.dataset.hex : code.dataset.dec;
    }
  };
  document.addEventListener('keydown', e => {
    if (e.isComposing || e.ctrlKey || e.metaKey || e.altKey) return;
    if (e.key === 'Escape') {
      for (const d of all('header details[open]')) { d.open = false; $('summary',d).focus(); }
      if (mobile.matches && !side.hidden) { sidebar(false); toggle.focus(); }
      else if (e.target.matches('input[type=search]') && !e.target.value) e.target.blur();
    }
    if (e.target.matches('input,select,textarea') || e.target.isContentEditable) return;
    if (e.key === '.') { e.preventDefault(); sidebar(true); find.focus(); }
    if (e.key === '/' && $('#search')) { e.preventDefault(); if (mobile.matches) sidebar(false); $('#search').focus(); }
  });
})();
