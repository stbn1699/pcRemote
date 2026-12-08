// Traduction du site : la page est écrite en français, les autres langues sont dans lang/<code>.json.
// Langue choisie : ?lang=xx, sinon le dernier choix du menu, sinon celle du navigateur, sinon l'anglais.
(() => {
  const LANGS = ["fr", "en", "es", "pt", "it", "de", "ru", "ar", "ja", "zh"];
  const DEFAULTS = { "hero.versionOf": "Version {0} · {1}" };
  const known = code => {
    code = (code || "").toLowerCase().split("-")[0];
    return LANGS.includes(code) ? code : null;
  };

  let saved = null;
  try { saved = known(localStorage.getItem("lang")); } catch { }
  const lang = known(new URLSearchParams(location.search).get("lang")) || saved
    || (navigator.languages || [navigator.language]).map(known).find(Boolean) || "en";

  const root = document.documentElement;
  let strings = {};

  const setLang = code => {
    root.lang = code;
    root.dir = code === "ar" ? "rtl" : "ltr";
  };

  const apply = () => {
    const each = (attr, fn) => document.querySelectorAll(`[${attr}]`).forEach(el => {
      const value = strings[el.getAttribute(attr)];
      if (value != null) fn(el, value);
    });
    each("data-i18n", (el, v) => el.textContent = v);
    each("data-i18n-html", (el, v) => el.innerHTML = v);
    each("data-i18n-content", (el, v) => el.setAttribute("content", v));
    each("data-i18n-aria", (el, v) => el.setAttribute("aria-label", v));
  };

  const domReady = new Promise(resolve => document.readyState === "loading"
    ? document.addEventListener("DOMContentLoaded", resolve, { once: true })
    : resolve());

  let ready;
  if (lang === "fr") {
    ready = domReady;
  } else {
    // Page masquée le temps de charger la traduction, pour ne pas voir le français passer.
    root.classList.add("i18n-wait");
    const reveal = () => {
      if (!root.classList.contains("i18n-wait")) return;
      root.classList.remove("i18n-wait");
      // Le navigateur a voulu aller à l'ancre (#faq...) pendant que la page était masquée : on y retourne.
      document.getElementById(decodeURIComponent(location.hash.slice(1)))?.scrollIntoView();
    };
    setTimeout(reveal, 1500);
    setLang(lang);
    const load = fetch(`lang/${lang}.json`).then(r => r.ok ? r.json() : Promise.reject());
    ready = Promise.all([load, domReady])
      .then(([json]) => { strings = json; apply(); })
      .catch(() => setLang("fr"))
      .finally(reveal);
  }

  domReady.then(() => {
    const select = document.getElementById("lang");
    if (!select) return;
    select.value = root.lang;
    select.addEventListener("change", () => {
      try { localStorage.setItem("lang", select.value); } catch { }
      const url = new URL(location.href);
      url.searchParams.delete("lang");
      history.replaceState(null, "", url);
      location.reload();
    });
  });

  window.i18n = {
    lang,
    ready,
    t: (key, ...args) => (strings[key] ?? DEFAULTS[key] ?? key).replace(/\{(\d+)\}/g, (_, i) => args[i]),
  };
})();
