import { useEffect, useMemo, useRef, useState } from 'react';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, download, upload } from '../../api/client';
import { useAuth } from '../../auth/AuthContext';
import { Dialog, ErrorAlert, Pager, SearchBox, useDebounced } from '../../components/ui';
import { loadLanguages, refreshTranslations, useT, type Language } from '../../i18n';

/** A row of the Translation Manager (GET /system|/platform/translations/{language}). */
interface TranslationRow { textKey: string; englishText?: string | null; globalText?: string | null; organisationText?: string | null; modifiedAt?: string | null }
interface TranslationPage { items: TranslationRow[]; total: number }
interface SaveResult { added: number; updated: number; removed: number; unchanged: number }

const PAGE = 50;
const LANG_CODE = /^[a-z]{2}(-[A-Z]{2})?$/;

/**
  Translation Manager. scope 'global' (Platform › Translations): the text every organisation sees, in every language,
  and the languages on offer; SYSTEM organisation only. scope 'tenant' (Administration › Translations): the
  organisation's own wording, which wins over the global text for its users only.
*/
export function TranslationsPage({ scope }: { scope: 'global' | 'tenant' }) {
  const t = useT();
  const { user } = useAuth();
  const queryClient = useQueryClient();
  const base = scope === 'global' ? '/system' : '/platform';
  const languages = useQuery({
    queryKey: ['languages', scope],
    queryFn: () => (scope === 'global' ? api.get<Language[]>('/system/languages') : loadLanguages(true)),
  });
  const [language, setLanguage] = useState('');
  const list = languages.data ?? [];
  // Start on the first language other than English: that is usually the one being translated.
  useEffect(() => {
    if (!language && list.length) setLanguage((list.find((l) => l.code !== 'en' && l.isActive) ?? list[0]!).code);
  }, [language, list]);
  const current = list.find((l) => l.code === language);

  const [search, setSearch] = useState('');
  const term = useDebounced(search.trim(), 300);
  const [missing, setMissing] = useState(false);
  // Organisation scope only: everything, or just the master data (category, status... names).
  const [show, setShow] = useState<'all' | 'data'>('all');
  const prefix = scope === 'tenant' && show === 'data' ? 'data.' : '';
  const [page, setPage] = useState(1);
  useEffect(() => setPage(1), [term, missing, language, prefix]);

  const rows = useQuery({
    queryKey: ['translations', scope, language, term, missing, prefix, page],
    enabled: !!language,
    placeholderData: keepPreviousData,
    queryFn: () => api.get<TranslationPage>(`${base}/translations/${encodeURIComponent(language)}?${new URLSearchParams({
      search: term, prefix, missing: String(missing), offset: String((page - 1) * PAGE), limit: String(PAGE),
    })}`),
  });

  // Edits not saved yet, by key. An empty text removes the row, so the key falls back.
  const [edits, setEdits] = useState<Record<string, string>>({});
  useEffect(() => setEdits({}), [language]);
  const dirty = Object.keys(edits).length;
  const [notice, setNotice] = useState('');

  const after = async (r: SaveResult, what: string) => {
    setEdits({});
    setNotice(t('translations.saved', '{{what}}: {{added}} added, {{updated}} changed, {{removed}} removed.', { what, ...r }));
    await queryClient.invalidateQueries({ queryKey: ['translations', scope] });
    await queryClient.invalidateQueries({ queryKey: ['languages'] });
    await queryClient.invalidateQueries({ queryKey: ['my-menu'] });
    await refreshTranslations(user?.tenantCode ?? 'public');
  };

  const save = useMutation({
    mutationFn: () => api.put<SaveResult>(`${base}/translations/${encodeURIComponent(language)}`, {
      items: Object.entries(edits).map(([key, text]) => ({ key, text: text.trim() || null })),
    }),
    onSuccess: (r) => after(r, t('translations.savedChanges', 'Saved')),
  });

  const file = useRef<HTMLInputElement>(null);
  const importFile = useMutation({
    mutationFn: (f: File) => upload<SaveResult>(`${base}/translations/${encodeURIComponent(language)}/import`, f),
    onSuccess: (r) => after(r, t('translations.imported', 'Imported')),
  });
  const exportFile = useMutation({
    mutationFn: (missingOnly: boolean) => download(`${base}/translations/${encodeURIComponent(language)}/export?missing=${missingOnly}`, `translations-${language}.xlsx`),
  });

  const [languageDialog, setLanguageDialog] = useState<Language | 'new' | null>(null);
  const items = rows.data?.items ?? [];
  const valueOf = (r: TranslationRow) => edits[r.textKey] ?? (scope === 'global' ? r.globalText : r.organisationText) ?? '';
  const pct = current && current.totalKeys ? Math.round((current.translatedKeys / current.totalKeys) * 100) : 0;

  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">{scope === 'global' ? t('menu.PLATFORM', 'Platform') : t('menu.ADMIN', 'Administration')}</p>
          <h1 className="page-title">{t('translations.title', 'Translations')}</h1>
          <p className="sub">
            {scope === 'global'
              ? t('translations.subGlobal', 'The text of every screen, in every language. Every organisation sees this text unless it has its own wording. Leave a text empty to fall back to English.')
              : t('translations.subTenant', "Your organisation's own wording. It wins over the standard text for your users only. Leave it empty to use the standard text.")}
          </p>
        </div>
        <div className="actions">
          {scope === 'global' && <button type="button" className="btn" onClick={() => setLanguageDialog('new')}>{t('translations.addLanguage', 'Add language')}</button>}
          <button type="button" className="btn" disabled={!language || exportFile.isPending} onClick={() => exportFile.mutate(missing)}>{t('translations.export', 'Export to Excel')}</button>
          <button type="button" className="btn" disabled={!language || importFile.isPending} onClick={() => file.current?.click()}>
            {importFile.isPending ? t('translations.importing', 'Importing…') : t('translations.import', 'Import from Excel')}
          </button>
          <input ref={file} type="file" hidden accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
            onChange={(e) => { const f = e.target.files?.[0]; if (f) importFile.mutate(f); e.target.value = ''; }} />
          <button type="button" className="btn primary" disabled={!dirty || save.isPending} onClick={() => save.mutate()}>
            {save.isPending ? t('common.saving', 'Saving…') : dirty ? t('translations.saveCount', 'Save {{count}} changes', { count: dirty }) : t('common.save', 'Save')}
          </button>
        </div>
      </div>

      <div className="toolbar filters" style={{ marginBottom: 12 }}>
        <label className="field" style={{ minWidth: 220 }}>
          <span className="label">{t('translations.language', 'Language')}</span>
          <select className="input" value={language} onChange={(e) => {
            if (dirty && !window.confirm(t('translations.discard', 'Discard the changes you have not saved?'))) return;
            setLanguage(e.target.value);
          }}>
            {list.map((l) => <option key={l.code} value={l.code}>{l.name} · {l.nativeName} ({l.code}){l.isActive ? '' : ` · ${t('common.inactive', 'Inactive')}`}</option>)}
          </select>
        </label>
        <div className="field grow">
          <span className="label">{t('translations.search', 'Search')}</span>
          <SearchBox value={search} onChange={setSearch} busy={rows.isFetching} label={t('translations.searchLabel', 'Search translations')}
            placeholder={t('translations.searchPlaceholder', 'Find by key, English or translation')} />
        </div>
        {scope === 'tenant' && (
          <label className="field" style={{ minWidth: 180 }}>
            <span className="label">{t('translations.show', 'Show')}</span>
            <select className="input" value={show} onChange={(e) => setShow(e.target.value as 'all' | 'data')}>
              <option value="all">{t('translations.showAll', 'All text')}</option>
              <option value="data">{t('translations.showData', 'Master data names')}</option>
            </select>
          </label>
        )}
        <label className="check"><input type="checkbox" checked={missing} onChange={(e) => setMissing(e.target.checked)} />{t('translations.missingOnly', 'Missing translations only')}</label>
        {scope === 'global' && current && (
          <button type="button" className="btn small" onClick={() => setLanguageDialog(current)}>{t('translations.editLanguage', 'Language settings')}</button>
        )}
      </div>

      {current && scope === 'global' && (
        <p className="help" style={{ marginTop: 0 }}>
          {t('translations.progress', '{{name}}: {{done}} of {{total}} texts translated ({{pct}}%).', { name: current.name, done: current.translatedKeys, total: current.totalKeys, pct })}
        </p>
      )}
      {notice && <div className="alert info" role="status" style={{ marginBottom: 12 }}>{notice}</div>}
      <ErrorAlert error={languages.error ?? rows.error ?? save.error ?? importFile.error ?? exportFile.error} />

      <div className="table-wrap">
        <table className="t">
          <thead>
            <tr>
              <th style={{ width: '22%' }}>{t('translations.key', 'Key')}</th>
              <th style={{ width: scope === 'global' ? '36%' : '26%' }}>{t('translations.english', 'English')}</th>
              {scope === 'tenant' && <th style={{ width: '22%' }}>{t('translations.standard', 'Standard text')}</th>}
              <th>{scope === 'global' ? (current?.name ?? t('translations.translation', 'Translation')) : t('translations.yourWording', 'Your wording')}</th>
            </tr>
          </thead>
          <tbody>
            {items.map((r) => {
              const value = valueOf(r);
              const changed = r.textKey in edits;
              const placeholder = scope === 'global'
                ? (language === 'en' ? '' : t('translations.notTranslated', 'Not translated: English is shown'))
                : (r.globalText ?? r.englishText ?? '');
              return (
                <tr key={r.textKey}>
                  <td className="mono help" style={{ wordBreak: 'break-all' }}>{r.textKey}</td>
                  <td>{r.englishText ?? <span className="help">—</span>}</td>
                  {scope === 'tenant' && <td className="help">{language === 'en' ? r.englishText : (r.globalText ?? <em>{t('translations.notTranslatedShort', 'Not translated')}</em>)}</td>}
                  <td>
                    <textarea className="input" rows={Math.min(4, Math.max(1, Math.ceil((value.length || placeholder.length) / 60)))} value={value}
                      placeholder={placeholder} dir="auto" aria-label={`${r.textKey} (${language})`}
                      style={{ minHeight: 34, resize: 'vertical', borderColor: changed ? 'var(--accent)' : undefined }}
                      onChange={(e) => setEdits((x) => ({ ...x, [r.textKey]: e.target.value }))} />
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
        {!rows.isLoading && items.length === 0 && (
          <div className="empty">{missing ? t('translations.noneMissing', 'Nothing is missing. Every text has a translation.') : t('translations.noMatch', 'No text matches.')}</div>
        )}
      </div>
      <Pager page={page} pageSize={PAGE} total={rows.data?.total ?? 0} onPage={(p) => {
        if (dirty && !window.confirm(t('translations.discard', 'Discard the changes you have not saved?'))) return;
        setEdits({});
        setPage(p);
      }} busy={rows.isFetching} />
      {languageDialog && <LanguageDialog language={languageDialog === 'new' ? null : languageDialog} onClose={() => setLanguageDialog(null)}
        onSaved={async (code) => { await queryClient.invalidateQueries({ queryKey: ['languages'] }); await loadLanguages(true); setLanguage(code); setLanguageDialog(null); }} />}
    </>
  );
}

/** Add a language, or change its names, right-to-left layout, order or whether it is offered. */
export function LanguageDialog({ language, onClose, onSaved }: { language: Language | null; onClose: () => void; onSaved: (code: string) => void }) {
  const t = useT();
  const [f, setF] = useState({
    code: language?.code ?? '', name: language?.name ?? '', nativeName: language?.nativeName ?? '', isRtl: language?.isRtl ?? false,
    sortOrder: String(language?.sortOrder ?? 100), isActive: language?.isActive ?? true,
  });
  // Suggest the names from the browser when a new code is typed (hi → Hindi · हिन्दी).
  const suggested = useMemo(() => {
    if (language || !LANG_CODE.test(f.code)) return null;
    try {
      return { name: new Intl.DisplayNames(['en'], { type: 'language' }).of(f.code) ?? '', nativeName: new Intl.DisplayNames([f.code], { type: 'language' }).of(f.code) ?? '' };
    } catch { return null; }
  }, [f.code, language]);
  const save = useMutation({
    mutationFn: () => api.put(`/system/languages/${encodeURIComponent(f.code)}`, {
      name: (f.name || suggested?.name || '').trim(), nativeName: (f.nativeName || suggested?.nativeName || '').trim(), isRtl: f.isRtl,
      sortOrder: Number(f.sortOrder) || 0, isActive: f.isActive, rowVersion: language?.rowVersion ?? null,
    }),
    onSuccess: () => onSaved(f.code),
  });
  const valid = LANG_CODE.test(f.code) && !!(f.name || suggested?.name) && !!(f.nativeName || suggested?.nativeName);
  return (
    <Dialog title={language ? t('translations.languageTitle', 'Language: {{name}}', { name: language.name }) : t('translations.addLanguage', 'Add language')} onClose={onClose}
      footer={<>
        <button type="button" className="btn" onClick={onClose}>{t('common.cancel', 'Cancel')}</button>
        <button type="button" className="btn primary" disabled={!valid || save.isPending} onClick={() => save.mutate()}>{save.isPending ? t('common.saving', 'Saving…') : t('common.save', 'Save')}</button>
      </>}>
      <ErrorAlert error={save.error} />
      <label className="field">
        <span className="label">{t('translations.code', 'Language code')}</span>
        <input className="input" value={f.code} disabled={!!language} placeholder="hi, ar, pt-BR" onChange={(e) => setF({ ...f, code: e.target.value.trim() })} />
        <span className="help">{t('translations.codeHelp', 'Two small letters (ISO 639-1), optionally a country: hi, ar, fr, pt-BR.')}</span>
      </label>
      <label className="field">
        <span className="label">{t('translations.name', 'Name in English')}</span>
        <input className="input" value={f.name} placeholder={suggested?.name} onChange={(e) => setF({ ...f, name: e.target.value })} />
      </label>
      <label className="field">
        <span className="label">{t('translations.nativeName', 'Name in the language itself')}</span>
        <input className="input" value={f.nativeName} placeholder={suggested?.nativeName} dir="auto" onChange={(e) => setF({ ...f, nativeName: e.target.value })} />
      </label>
      <label className="field">
        <span className="label">{t('common.order', 'Order')}</span>
        <input className="input" type="number" min={0} value={f.sortOrder} onChange={(e) => setF({ ...f, sortOrder: e.target.value })} />
      </label>
      <label className="check"><input type="checkbox" checked={f.isRtl} onChange={(e) => setF({ ...f, isRtl: e.target.checked })} />{t('translations.rtl', 'Written right to left (Arabic, Urdu, Hebrew)')}</label>
      <label className="check"><input type="checkbox" checked={f.isActive} disabled={f.code === 'en'} onChange={(e) => setF({ ...f, isActive: e.target.checked })} />{t('translations.active', 'Offered to users')}</label>
    </Dialog>
  );
}
