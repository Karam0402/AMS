import { useRef, useState, type ChangeEvent } from 'react';
import { LOGO_ACCEPT, LOGO_MAX_BYTES, logoType, readAsDataUrl } from '../../api/logo';
import { useT } from '../../i18n';

/** A logo chosen on the settings screen and not saved yet. null = remove the saved logo. */
export interface LogoDraft { dataUrl: string; fileName: string; contentType: string }

/**
  Company logo on Organisation settings › Regional: shows the current logo (or the one just chosen), lets the user
  choose another PNG, JPG or SVG up to 512 KB, or remove it. Nothing is stored until Save settings.
*/
export function CompanyLogoField({ current, draft, onChange }: {
  current: string | null;
  draft: LogoDraft | null | undefined;
  onChange: (draft: LogoDraft | null | undefined) => void;
}) {
  const t = useT();
  const input = useRef<HTMLInputElement>(null);
  const [error, setError] = useState<string | null>(null);
  const shown = draft === undefined ? current : draft?.dataUrl ?? null;

  const choose = async (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file) return;
    const type = logoType(file);
    if (!type) { setError(t('settings.logo.badType', 'Choose a PNG, JPG or SVG image.')); return; }
    if (file.size > LOGO_MAX_BYTES) { setError(t('settings.logo.tooBig', 'The logo must be 512 KB or smaller. This file is {{size}} KB.', { size: Math.ceil(file.size / 1024) })); return; }
    if (file.size === 0) { setError(t('settings.logo.empty', 'This file is empty.')); return; }
    try {
      const dataUrl = await readAsDataUrl(file);
      // A file renamed to .png that is not really an image fails here, before it is shown or sent.
      await new Promise<void>((resolve, reject) => { const img = new Image(); img.onload = () => resolve(); img.onerror = () => reject(new Error('bad image')); img.src = dataUrl; });
      setError(null);
      onChange({ dataUrl, fileName: file.name, contentType: type });
    } catch {
      setError(t('settings.logo.unreadable', 'This file is not a picture that can be shown. Choose a PNG, JPG or SVG image.'));
    }
  };

  return (
    <div className="field af-full">
      <span className="label">{t('settings.logo.label', 'Company logo')}</span>
      <div className="logo-field">
        <div className="logo-preview" aria-live="polite">
          {shown
            ? <img src={shown} alt={t('settings.logo.previewAlt', 'Company logo preview')} />
            : <span className="help">{t('settings.logo.none', 'No logo')}</span>}
        </div>
        <div className="logo-actions">
          <div className="logo-buttons">
            <button type="button" className="btn small" onClick={() => input.current?.click()}>
              {shown ? t('settings.logo.change', 'Change logo') : t('settings.logo.upload', 'Upload logo')}
            </button>
            {shown && (
              <button type="button" className="btn small danger-text" onClick={() => { setError(null); onChange(current ? null : undefined); }}>
                {t('settings.logo.remove', 'Remove')}
              </button>
            )}
            {draft !== undefined && current && (
              <button type="button" className="btn small" onClick={() => { setError(null); onChange(undefined); }}>
                {t('settings.logo.undo', 'Keep saved logo')}
              </button>
            )}
          </div>
          <input ref={input} type="file" accept={LOGO_ACCEPT} hidden onChange={choose} />
          {error
            ? <span className="error-text" role="alert">{error}</span>
            : <span className="help">
                {draft === undefined
                  ? t('settings.logo.help', 'PNG, JPG or SVG, up to 512 KB. A wide logo on a transparent background works best. Shown in the top bar, on PDF and Excel reports and on labels.')
                  : draft === null
                    ? t('settings.logo.willRemove', 'The logo will be removed when you save.')
                    : t('settings.logo.willSave', '{{name}} will be saved when you save.', { name: draft.fileName })}
              </span>}
        </div>
      </div>
    </div>
  );
}
