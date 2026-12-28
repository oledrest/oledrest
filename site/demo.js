// The small demo on the front page: 3 minutes pass in 4 seconds, then the still parts get darker.
(function () {
  var demo = document.getElementById('demo'), time = document.getElementById('time'), buttons = demo.querySelectorAll('button'), started = false;
  function dim() { time.textContent = '3:00'; demo.classList.add('dim'); }
  function run() {
    if (started) return;
    started = true;
    if (matchMedia('(prefers-reduced-motion: reduce)').matches) { dim(); return; }
    var from = Date.now(), t = setInterval(function () {
      var s = Math.min(180, Math.floor((Date.now() - from) / 4000 * 180));
      time.textContent = Math.floor(s / 60) + ':' + ('0' + s % 60).slice(-2);
      if (s === 180) { clearInterval(t); dim(); }
    }, 50);
  }
  buttons.forEach(function (b) {
    b.addEventListener('click', function () {
      demo.dataset.level = b.dataset.l;
      buttons.forEach(function (x) { x.setAttribute('aria-pressed', x === b); });
    });
  });
  if (!('IntersectionObserver' in window)) { run(); return; }
  new IntersectionObserver(function (e, o) { if (e[0].isIntersecting) { o.disconnect(); run(); } }, { threshold: 0.4 }).observe(demo);
})();
