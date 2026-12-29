// The scene on the front page: four steps that show what OLEDRest does. It plays by itself, or waits for "Watch demo" if animations are off in Windows.
(function () {
  var demo = document.getElementById('demo'), say = document.getElementById('say'), play = document.getElementById('play');
  var steps = document.querySelectorAll('[data-s]'), levels = document.querySelectorAll('[data-l]');
  var texts = [
    'Desktop icons, a channel logo and the taskbar stand still for hours. Bright spots like these can burn in.',
    'After 3 to 5 minutes, OLEDRest makes only these parts darker. The moving video stays as it is.',
    'Point at a darker part with the mouse, and it is bright again. Try it on the picture.',
    'Video paused and nobody there? After about 2½ minutes the screen goes black. Any key or mouse movement brings it back.'
  ];
  var seconds = [6, 6, 5, 6], step = 1, timer = 0, auto = false, chosen = false;
  function show(n) {
    step = n; demo.dataset.step = n; say.textContent = texts[n - 1];
    steps.forEach(function (b) { b.setAttribute('aria-pressed', +b.dataset.s === n); });
  }
  function next() { clearTimeout(timer); if (auto) timer = setTimeout(function () { show(step % 4 + 1); next(); }, seconds[step - 1] * 1000); }
  function run(yes, moving) {
    auto = yes; play.textContent = yes ? 'Pause' : 'Watch demo'; play.classList.toggle('start', !yes);
    say.setAttribute('aria-live', yes ? 'off' : 'polite'); demo.classList.toggle('play', moving); next();
  }
  document.getElementById('steps').hidden = document.getElementById('tools').hidden = false;
  play.addEventListener('click', function () { chosen = true; run(!auto, !auto); });
  steps.forEach(function (b) { b.addEventListener('click', function () { chosen = true; run(false, demo.classList.contains('play')); show(+b.dataset.s); }); });
  levels.forEach(function (b) {
    b.addEventListener('click', function () {
      chosen = true; demo.dataset.level = b.dataset.l; run(false, demo.classList.contains('play')); show(2);
      levels.forEach(function (x) { x.setAttribute('aria-pressed', x === b); });
    });
  });
  show(1); run(false, false);
  if (matchMedia('(prefers-reduced-motion: reduce)').matches) return;
  if (!('IntersectionObserver' in window)) { run(true, true); return; }
  new IntersectionObserver(function (e) { if (!chosen) run(e[0].isIntersecting, e[0].isIntersecting); }, { threshold: 0.4 }).observe(demo);
})();
