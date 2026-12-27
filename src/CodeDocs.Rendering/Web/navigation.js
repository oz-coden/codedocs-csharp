(() => {
  'use strict';
  const { $, all, pref, press, make, load, notify } = window.CodeDocs;
  const config = document.documentElement.dataset;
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

  $('#reset').addEventListener('click', () => {
    pref('sidebar',null);
    sidebar(!mobile.matches);
    terms.fill('');
    for (const d of all('details',explorer)) pref('branch.' + $('a',d).getAttribute('href').slice(config.root.length),null);
    selectNav(0);
  });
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
      const labels = [link.textContent];
      for (let branch = link.closest('details'); branch; branch = branch.parentElement.closest('details'))
        labels.unshift(branch.firstElementChild.textContent);
      link.hidden = !link.parentElement.matches('summary') && !labels.join('.').toLowerCase().includes(term);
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

  window.CodeDocs.contents = {
    headings, highlight,
    refresh() {
      visibleHeadings = headings.filter(h => !h.closest('[hidden]'));
      highlight();
    }
  };
})();
