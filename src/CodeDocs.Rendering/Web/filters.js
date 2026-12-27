(() => {
  'use strict';
  const { $, all, make, pref, press, contents } = window.CodeDocs;
  function setupFilter(refresh) {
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
      const origin = facet('Origin',new Map([['False','Declared'],['True','Implicit']]),(r,v) => r.dataset.implicit === v);
      if (origin && rows.some(r => r.dataset.implicit === 'True')) {
        origin.value = pref('origin') ?? '';
        origin.onchange = () => { pref('origin',origin.value); update(); };
      } else if (origin) origin.hidden = true;
      if (rows.some(r => r.dataset.generated === 'True'))
        facet('Source',new Map([['True','Generated file'],['False','Other source']]),(r,v) => r.dataset.generated === v);
      facet('Deprecation',new Map([['True','Obsolete'],['False','Not obsolete']]),(r,v) => r.dataset.obsolete === v);
      const files = new Map(rows.map(r => [r,JSON.parse(r.dataset.files)]));
      facet('Declared in',new Map([...files.values()].flat().map(f => [f,f])),(r,v) => files.get(r).includes(v));
    } else {
      project = facet('All projects',new Map(rows.map(r => [r.dataset.project,r.dataset.label])),(r,v) => r.dataset.project === v,true);
    }
    const reset = make('button','Reset',$('.facets'));
    $('#reset').addEventListener('click', () => reset.click());
    reset.onclick = () => {
      pref('origin',null);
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
      $('.status').textContent = count === rows.length ? '' : count + ' / ' + rows.length + ' matches' + (extra ? ' + linked member' : '');
      refresh();
    }
    box.oninput = () => update();
    return id => {
      if (project && (id.startsWith('p-') || !id)) project.value = id.slice(2);
      update(id);
    };
  }
  const reveal = setupFilter(contents.refresh);
  function navigate() {
    const id = location.hash.slice(1);
    reveal(id);
    const dest = document.getElementById(id);
    if (dest) {
      dest.scrollIntoView();
      if (dest.matches('article') && document.activeElement?.closest('aside,.members'))
        $('h3 a',dest).focus({preventScroll:true});
    }
    contents.highlight();
  }
  addEventListener('hashchange',navigate);
  document.addEventListener('click',e => {
    const a = e.target.closest('a');
    if (a && a.href === location.href && a.hash) navigate();
  });
  window.CodeDocs.navigate = navigate;
})();
