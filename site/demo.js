// The small scene on the front page. It shows in a loop what OLEDRest does, sped up. If animations are off in Windows, it waits for Play.
(function () {
  var demo = document.getElementById('demo'), time = document.getElementById('time'), say = document.getElementById('say'), play = document.getElementById('play');
  var buttons = demo.querySelectorAll('[data-l]'), at = 0, last = 0, timer = 0, on = false, chosen = false, step = -1;
  var steps = [
    { until: 5, cls: '', text: 'The hills move. The score, the map and the health bar stand still.' },
    { until: 11, cls: 'dim', text: 'After 3 minutes, only what stands still gets darker.' },
    { until: 15, cls: 'dim point', text: 'Point at something, and it is bright again.' },
    { until: 19, cls: 'dim black', text: 'You leave: the screen goes black. Any key brings it back.' }
  ];
  function show() {
    var i = 0; while (at >= steps[i].until) i++;
    var s = i ? 180 : Math.min(180, Math.floor(at / steps[0].until * 180));
    time.textContent = Math.floor(s / 60) + ':' + ('0' + s % 60).slice(-2);
    if (i === step) return;
    step = i; say.textContent = steps[i].text;
    demo.className = 'demo ' + steps[i].cls + (on ? ' play' : '');
  }
  function tick() { var now = Date.now(); at = (at + Math.min(1, (now - last) / 1000)) % 19; last = now; show(); }
  function run(yes) {
    if (yes === on) return;
    on = yes; play.textContent = on ? 'Pause' : 'Play'; demo.classList.toggle('play', on);
    clearInterval(timer); if (on) { last = Date.now(); timer = setInterval(tick, 50); }
  }
  play.hidden = false;
  play.addEventListener('click', function () { chosen = true; run(!on); });
  buttons.forEach(function (b) {
    b.addEventListener('click', function () {
      demo.dataset.level = b.dataset.l; at = steps[0].until; show();
      buttons.forEach(function (x) { x.setAttribute('aria-pressed', x === b); });
    });
  });
  show();
  var still = matchMedia('(prefers-reduced-motion: reduce)').matches;
  if (still) { say.textContent = 'Press Play to see what OLEDRest does.'; return; }
  if (!('IntersectionObserver' in window)) { run(true); return; }
  new IntersectionObserver(function (e) { if (!chosen) run(e[0].isIntersecting); }, { threshold: 0.4 }).observe(demo);
})();
