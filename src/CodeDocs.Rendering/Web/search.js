(() => {
  'use strict';
  const { $, make, load, prefix } = window.CodeDocs;
  const box = $('#search'), panel = $('#suggestions'), results = $('#matches');
  const pageSize = 40, filters = {};
  let data, ready, worker, guard, delay, revision = 0, selected = -1, page = 1, hits = [];
  function suggestions(visible) {
    panel.hidden = !visible;
    if (!visible) $('#search-status').textContent = '';
    if (results) return;
    box.setAttribute('aria-expanded',String(visible));
    box.removeAttribute('aria-activedescendant');
  }
  if (!results) {
    box.setAttribute('role','combobox');
    box.setAttribute('aria-autocomplete','list');
    panel.setAttribute('role','listbox');
    panel.setAttribute('aria-label','Search results');
    suggestions(false);
  }
  function search(entries, request, patterns) {
    const evaluate = compileQuery(request.q,patterns);
    const constraints = Object.entries(request.filters).filter(([,v]) => v);
    const matches = [];
    for (let i = 0; i < entries.length; i++) {
      const item = entries[i];
      if (constraints.some(([k,v]) => Array.isArray(item[k]) ? !item[k].includes(v) : String(item[k]) !== v)) continue;
      const score = evaluate(item);
      if (score) matches.push({i,score});
    }
    return matches.sort((a,b) => b.score-a.score || a.i-b.i).map(m => m.i);
  }
  function runWorker() {
    let entries;
    self.onmessage = e => {
      if (e.data.entries) { entries = e.data.entries; return; }
      try { postMessage({revision:e.data.revision, matches:search(entries,e.data,true)}); }
      catch (error) { postMessage({revision:e.data.revision, error:error.message}); }
    };
  }
  function background() {
    if (worker) return worker;
    const url = URL.createObjectURL(new Blob([compileQuery.toString(),'\n',search.toString(),'\n(',runWorker.toString(),')();'],{type:'text/javascript'}));
    try { worker = new Worker(url); } finally { URL.revokeObjectURL(url); }
    worker.onmessage = e => {
      if (e.data.revision !== revision) return;
      clearTimeout(guard); guard=null;
      show(e.data.matches,e.data.error);
    };
    worker.onerror = () => { stop(); show([], 'Search worker unavailable'); };
    worker.postMessage({entries:data});
    return worker;
  }
  function stop() {
    clearTimeout(guard); guard=null;
    worker?.terminate();worker=null;
  }
  function restore() {
    const params = new URLSearchParams(location.search);
    box.value = params.get('q') || '';
    page = Math.max(1,Number.parseInt(params.get('page'),10) || 1);
    for (const [key,select] of Object.entries(filters)) select.value = params.get(key) || '';
  }
  async function init() {
    await load('search-index');
    data = window.CODEDOCS_SEARCH;
    if (!results) return;
    for (const key of ['project','namespace','kind','static','async','obsolete','implicit','generated','documented','returns','param','extends','implements','attribute']) {
      const values = [...new Set(data.flatMap(item => item[key]).filter(v => v !== '' && v != null).map(String))].sort();
      if (!values.length) continue;
      const control = make('select','',$('#scope'));
      control.setAttribute('aria-label',key);
      control.add(new Option(key,''));
      for (const value of values) control.add(new Option(key+': '+value,value));
      filters[key] = control;
      control.onchange = () => queue(true);
    }
    const reset = make('button','Reset',$('#scope'));
    reset.onclick = () => { for (const f of Object.values(filters)) f.value='';box.value='';queue(true); };
    const query = box.value;
    restore();
    if (query !== '') box.value = query;
  }
  function save() {
    if (!results) return;
    const params = new URLSearchParams({q:box.value});
    for (const [key,control] of Object.entries(filters)) if (control.value) params.set(key,control.value);
    if (page>1) params.set('page',String(page));
    try { history.replaceState(null,'','?'+params); } catch { /* file URL restrictions */ }
  }
  function show(matches = [],error) {
    hits = matches;
    const list = results || panel;
    list.replaceChildren();selected = -1;
    const total = hits.length;
    if (results) {
      page = Math.min(page,Math.max(1,Math.ceil(total/pageSize)));
      save();
      $('#prev').disabled = page <= 1;
      $('#next').disabled = page*pageSize >= total;
      $('#result-count').textContent = error || total+' results · Page '+page;
    } else {
      suggestions(document.activeElement === box && box.value.trim() !== '');
      if (!panel.hidden) $('#search-status').textContent = error ||
        total + (total === 1 ? ' result available' : ' results available') +
        (total ? '. Use Up and Down arrows to select.' : '.');
      if (error) make('p',error,list);
    }
    const start = results ? (page-1)*pageSize : 0;
    for (const i of hits.slice(start, start + (results ? pageSize : 8))) {
      const item = data[i];
      const a = make('a','',list);
      a.href = prefix+item.url;
      a.id='match-'+i;
      make('strong',item.signature || item.name,a);
      make('small',[item.kind,item.project,item.scope].filter(Boolean).join(' · '),a);
      if (item.summary) make('small',item.summary,a);
    }
    if (results) results.dispatchEvent(new Event('codedocs:results'));
    if (!results && !error)
      make('a','View all '+total+' results',list).href = prefix+'search.html?'+new URLSearchParams({q:box.value});
    if (!results) for (const link of panel.querySelectorAll('a')) {
      link.id ||= 'all-results';
      link.tabIndex = -1;
      link.setAttribute('role','option');
      link.setAttribute('aria-selected','false');
    }
  }
  function queue(reset) {
    const rev = ++revision;
    clearTimeout(delay);
    if (guard) { stop(); guard=null; }
    if (reset) page = 1;
    suggestions(false);selected=-1;
    if (!results && !box.value.trim()) return;
    delay = setTimeout(async () => {
      try {
        await (ready ??= init());
        if (revision !== rev) return;
        const request = {q:box.value,revision:rev,filters:Object.fromEntries(Object.entries(filters).map(([k,v])=>[k,v.value]))};
        if (!request.q.includes('/') && data.length < 2500) { show(search(data,request,false)); return; }
        try {
          background().postMessage(request);
          guard = setTimeout(() => { stop();show([],'Search timed out. Narrow your query.'); },2500);
        } catch {
          show(search(data,request,false));
        }
      } catch (error) { if (revision === rev) show([],error.message); }
    },reset ? 130 : 0);
  }
  box.oninput = () => queue(true);
  box.onfocus = () => { if (!results) queue(true); };
  box.onkeydown = e => {
    if (e.isComposing) return;
    if (e.key === 'Escape') { e.preventDefault();suggestions(false);box.blur();return; }
    if (panel.hidden) return;
    const links = [...panel.querySelectorAll('a')];
    if (!links.length) return;
    if (e.key === 'Enter' && selected >= 0) { e.preventDefault();links[selected].click();box.blur(); }
    if (e.key !== 'ArrowDown' && e.key !== 'ArrowUp') return;
    e.preventDefault();
    links[selected]?.classList.remove('selected');
    links[selected]?.setAttribute('aria-selected','false');
    if (selected === -1 && e.key === 'ArrowUp') selected = 0;
    selected = (selected + (e.key === 'ArrowDown' ? 1 : -1) + links.length) % links.length;
    links[selected].classList.add('selected');
    links[selected].setAttribute('aria-selected','true');
    box.setAttribute('aria-activedescendant',links[selected].id);
    links[selected].scrollIntoView({block:'nearest'});
  };
  document.addEventListener('click', e => { if (!e.target.closest('.global') || e.target.closest('a')) suggestions(false); });
  document.addEventListener('focusin', e => { if (!e.target.closest('.global')) suggestions(false); });
  if (results) {
    box.form.onsubmit = e => { e.preventDefault();queue(true); };
    $('#prev').onclick = () => { page--;show(hits);scrollTo(0,0); };
    $('#next').onclick = () => { page++;show(hits);scrollTo(0,0); };
    queue(false);
  }
})();
