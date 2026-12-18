/*
  Screen text in the user's language.
  Every label is written as t(<key>, <English text>), for example t("login.title", "Sign in"). The English in the code is the default; the text people
  actually see comes from the database (Core.Translation, maintained in the Translation Manager), loaded as one bundle
  per language from GET /i18n/bundle/{language}. A copy of the bundle is kept on this device and its version is checked
  on every load, so a change made in the Translation Manager shows up on the next page load without a redeploy.
  Which language: the user's own (user master or the switcher in the top bar), otherwise the organisation's, otherwise
  English. Before sign-in, the language last chosen on this device.
*/
import i18n from 'i18next';
import { initReactI18next, useTranslation } from 'react-i18next';
import { api } from '../api/client';
import en from './en.json';

const NS = 'translation';
const DEVICE_LANGUAGE = 'ams.lang';
const CACHE = 'ams.i18n.';

void i18n.use(initReactI18next).init({
  resources: { en: { [NS]: en as Record<string, string> } },
  lng: 'en',
  fallbackLng: 'en',
  keySeparator: false,
  nsSeparator: false,
  interpolation: { escapeValue: false },
  returnEmptyString: false,
  react: { useSuspense: false },
});

export { i18n };

/** The translate function, re-rendering the component when the language changes. */
export function useT() {
  return useTranslation().t;
}

export interface Language { code: string; name: string; nativeName: string; isRtl: boolean; isActive: boolean; sortOrder?: number; translatedKeys: number; totalKeys: number; rowVersion?: string }
interface Bundle { language: string; version: string; resources?: Record<string, string> | null }
interface Cached { version: string; resources: Record<string, string> }

let languages: Promise<Language[]> | null = null;
/** The languages on offer (cached for the page's life; call with fresh=true after adding one). */
export function loadLanguages(fresh = false): Promise<Language[]> {
  if (fresh || !languages) languages = api.get<Language[]>('/i18n/languages').catch(() => { languages = null; return []; });
  return languages;
}

export const deviceLanguage = () => localStorage.getItem(DEVICE_LANGUAGE) ?? 'en';
export const setDeviceLanguage = (code: string) => localStorage.setItem(DEVICE_LANGUAGE, code);

function readCache(key: string): Cached | null {
  try { return JSON.parse(localStorage.getItem(key) ?? 'null') as Cached | null; } catch { return null; }
}

function apply(language: string, resources: Record<string, string>) {
  // The server's bundle is already complete (English under the language's text); the code's English fills any key the
  // server does not know yet, such as one added in this release before the database seed ran.
  i18n.addResourceBundle(language, NS, { ...(en as Record<string, string>), ...resources }, false, true);
}

let current = '';
/**
  Shows the screens in a language: at once from this device's copy, then from the server when its version differs.
  scope keeps one copy per organisation (signed in) or 'public' (sign-in page).
*/
export async function switchLanguage(language: string, scope: string, force = false): Promise<void> {
  const lang = language || 'en';
  const key = `${CACHE}${scope}.${lang}`;
  const id = `${scope}.${lang}`;
  const cached = readCache(key);
  if (cached && (current !== id || force)) apply(lang, cached.resources);
  current = id;
  await i18n.changeLanguage(lang);
  setDirection(lang);
  try {
    const head = await api.get<Bundle>(`/i18n/bundle/${encodeURIComponent(lang)}?versionOnly=true`);
    if (cached && cached.version === head.version && !force) return;
    const bundle = await api.get<Bundle>(`/i18n/bundle/${encodeURIComponent(lang)}`);
    const resources = bundle.resources ?? {};
    try { localStorage.setItem(key, JSON.stringify({ version: bundle.version, resources })); } catch { /* storage full: work from memory */ }
    if (current !== id) return;
    apply(lang, resources);
    await i18n.changeLanguage(lang);
    // Re-render screens already on show with the new text.
    i18n.emit('languageChanged', lang);
  } catch {
    // Offline or server error: keep the copy on this device, or the English in the code.
  }
}

const RTL = new Set(['ar', 'he', 'fa', 'ur', 'ps', 'sd', 'ug', 'yi', 'dv']);
function setDirection(lang: string) {
  void loadLanguages().then((list) => {
    const found = list.find((l) => l.code === lang);
    const rtl = found ? found.isRtl : RTL.has(lang.slice(0, 2));
    document.documentElement.dir = rtl ? 'rtl' : 'ltr';
  });
  document.documentElement.lang = lang;
}

/** After saving in the Translation Manager: fetch the bundle again so the change shows straight away. */
export function refreshTranslations(scope: string): Promise<void> {
  return switchLanguage(i18n.language, scope, true);
}
