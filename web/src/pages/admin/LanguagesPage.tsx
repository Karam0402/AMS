import { useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api/client';
import { ErrorAlert } from '../../components/ui';
import { loadLanguages, useT, type Language } from '../../i18n';
import { LanguageDialog } from './TranslationsPage';

/**
 * Platform › Languages: the languages master (Core.Language). Every Language dropdown (user, organisation settings,
 * the top-bar switcher, the sign-in page) offers the active languages kept here. SYSTEM organisation only.
 */
export function LanguagesPage() {
  const t = useT();
  const queryClient = useQueryClient();
  const list = useQuery({ queryKey: ['languages', 'all'], queryFn: () => api.get<Language[]>('/system/languages') });
  const [dialog, setDialog] = useState<Language | 'new' | null>(null);
  const rows = list.data ?? [];

  const saved = async () => {
    setDialog(null);
    await loadLanguages(true);
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['languages'] }),
      queryClient.invalidateQueries({ queryKey: ['lookup'] }),
    ]);
  };

  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">{t('menu.PLATFORM', 'Platform')}</p>
          <h1 className="page-title">{t('languages.title', 'Languages')}</h1>
          <p className="sub">{t('languages.sub', 'The languages the application offers. Every Language dropdown lists the active ones. Translate the screens in Translations.')}</p>
        </div>
        <div className="actions">
          <button type="button" className="btn primary" onClick={() => setDialog('new')}>{t('translations.addLanguage', 'Add language')}</button>
        </div>
      </div>
      <ErrorAlert error={list.error} />
      <div className="table-wrap">
        <table className="t clickable">
          <thead>
            <tr>
              <th>{t('languages.code', 'Code')}</th>
              <th>{t('translations.name', 'Name in English')}</th>
              <th>{t('translations.nativeName', 'Name in the language itself')}</th>
              <th>{t('languages.direction', 'Direction')}</th>
              <th className="num">{t('common.order', 'Order')}</th>
              <th className="num">{t('languages.translated', 'Translated')}</th>
              <th>{t('common.status', 'Status')}</th>
            </tr>
          </thead>
          <tbody>
            {rows.map((l) => (
              <tr key={l.code} tabIndex={0} onClick={() => setDialog(l)} onKeyDown={(e) => { if (e.key === 'Enter') setDialog(l); }}>
                <td className="mono">{l.code}</td>
                <td>{l.name}</td>
                <td dir="auto">{l.nativeName}</td>
                <td>{l.isRtl ? t('languages.rtl', 'Right to left') : t('languages.ltr', 'Left to right')}</td>
                <td className="num">{l.sortOrder}</td>
                <td className="num">{l.totalKeys ? `${Math.round((l.translatedKeys / l.totalKeys) * 100)}%` : '–'}</td>
                <td>{l.isActive ? t('common.active', 'Active') : <span className="help">{t('common.inactive', 'Inactive')}</span>}</td>
              </tr>
            ))}
            {!list.isLoading && rows.length === 0 && <tr><td colSpan={7} className="empty">{t('languages.none', 'No languages yet.')}</td></tr>}
          </tbody>
        </table>
      </div>
      {dialog && <LanguageDialog language={dialog === 'new' ? null : dialog} onClose={() => setDialog(null)} onSaved={saved} />}
    </>
  );
}
