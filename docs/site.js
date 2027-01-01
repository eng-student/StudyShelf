(function () {
  var c = window.SHELF || {}, h = location.hostname, p = location.pathname.split('/').filter(Boolean);
  var auto = /\.github\.io$/.test(h);
  var user = c.user || (auto ? h.split('.')[0] : ''), repo = c.repo || (auto && p[0]) || 'StudyShelf';
  if (user) {
    var g = 'https://github.com/' + user + '/' + repo;
    var d = g + '/releases/latest/download/';
    var to = { download: g + '/releases/latest/download/StudyShelf-Setup.exe', fedora: d + 'StudyShelf-Fedora.rpm', deb: d + 'StudyShelf-Ubuntu-Debian.deb', arch: d + 'StudyShelf-Arch.pkg.tar.zst', suse: d + 'StudyShelf-openSUSE.rpm', code: g, issues: g + '/issues', releases: g + '/releases' };
    document.querySelectorAll('[data-to]').forEach(function (a) { a.href = to[a.dataset.to]; });
    // show the Linux downloads only when the latest release really has them
    fetch('https://api.github.com/repos/' + user + '/' + repo + '/releases/latest').then(function (r) { return r.ok ? r.json() : null; }).then(function (rel) {
      if (rel && !rel.assets.some(function (x) { return x.name === 'StudyShelf-Ubuntu-Debian.deb'; }))
        document.querySelectorAll('.linux').forEach(function (e) { e.hidden = true; });
    }).catch(function () {});
  }
  if (c.kofi) document.querySelectorAll('[data-kofi]').forEach(function (e) {
    e.hidden = false;
    var a = e.matches('a') ? e : e.querySelector('a.button');
    a.href = 'https://ko-fi.com/' + encodeURIComponent(c.kofi);
  });

  var binder = document.querySelector('.binder'), tabs = [].slice.call(binder.querySelectorAll('[role=tab]'));
  function show(t, focus) {
    tabs.forEach(function (x) {
      var on = x === t;
      x.setAttribute('aria-selected', on); x.tabIndex = on ? 0 : -1;
      document.getElementById(x.getAttribute('aria-controls')).hidden = !on;
    });
    binder.style.setProperty('--c', t.style.getPropertyValue('--t'));
    if (focus) t.focus();
  }
  binder.classList.add('ready');
  tabs.forEach(function (t, i) {
    t.onclick = function () { show(t); };
    t.onkeydown = function (e) {
      var fwd = document.dir === 'rtl' ? 'ArrowLeft' : 'ArrowRight', back = document.dir === 'rtl' ? 'ArrowRight' : 'ArrowLeft';
      var n = e.key === fwd ? i + 1 : e.key === back ? i - 1 : e.key === 'Home' ? 0 : e.key === 'End' ? tabs.length - 1 : null;
      if (n !== null) { e.preventDefault(); show(tabs[(n + tabs.length) % tabs.length], true); }
    };
  });
  show(tabs[0]);
})();
