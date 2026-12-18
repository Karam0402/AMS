import { useMemo, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '../../api/client';
import type { Currency } from '../../api/currency';
import { Dialog, ErrorAlert, SearchBox } from '../../components/ui';
import { useT } from '../../i18n';

const CODE = /^[A-Z]{3}$/;

/**
 * Platform › Currencies: the currencies master (Core.Currency). Every Currency dropdown offers the active ones, and
 * amounts are shown with the symbol kept here (₹ for INR). SYSTEM organisation only.
 */
export function CurrenciesPage() {
  const t = useT();
  const queryClient = useQueryClient();
  const list = useQuery({ queryKey: ['currencies', 'all'], queryFn: () => api.get<Currency[]>('/system/currencies') });
  const [dialog, setDialog] = useState<Currency | 'new' | null>(null);
  const [search, setSearch] = useState('');
  const rows = useMemo(() => {
    const term = search.trim().toLowerCase();
    const all = list.data ?? [];
    return term ? all.filter((c) => `${c.code} ${c.name} ${c.symbol}`.toLowerCase().includes(term)) : all;
  }, [list.data, search]);

  const saved = async () => {
    setDialog(null);
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['currencies'] }),
      queryClient.invalidateQueries({ queryKey: ['lookup'] }),
    ]);
  };

  return (
    <>
      <div className="page-head">
        <div>
          <p className="crumbs">{t('menu.PLATFORM', 'Platform')}</p>
          <h1 className="page-title">{t('currencies.title', 'Currencies')}</h1>
          <p className="sub">{t('currencies.sub', 'The currencies the application offers. Every Currency dropdown lists the active ones, and amounts show the symbol kept here.')}</p>
        </div>
        <div className="actions">
          <button type="button" className="btn primary" onClick={() => setDialog('new')}>{t('currencies.add', 'Add currency')}</button>
        </div>
      </div>
      <div className="toolbar filters" style={{ marginBottom: 12 }}>
        <SearchBox value={search} onChange={setSearch} label={t('currencies.search', 'Search currencies')} placeholder={t('currencies.searchPlaceholder', 'Code, name or symbol')} />
        <span className="help">{t('currencies.count', '{{count}} currencies', { count: rows.length })}</span>
      </div>
      <ErrorAlert error={list.error} />
      <div className="table-wrap">
        <table className="t clickable">
          <thead>
            <tr>
              <th>{t('currencies.code', 'Code')}</th>
              <th>{t('currencies.name', 'Name')}</th>
              <th>{t('currencies.symbol', 'Symbol')}</th>
              <th className="num">{t('currencies.decimals', 'Decimals')}</th>
              <th className="num">{t('currencies.example', 'Shown as')}</th>
              <th className="num">{t('common.order', 'Order')}</th>
              <th>{t('common.status', 'Status')}</th>
            </tr>
          </thead>
          <tbody>
            {rows.map((c) => (
              <tr key={c.code} tabIndex={0} onClick={() => setDialog(c)} onKeyDown={(e) => { if (e.key === 'Enter') setDialog(c); }}>
                <td className="mono">{c.code}</td>
                <td>{c.name}</td>
                <td dir="auto">{c.symbol}</td>
                <td className="num">{c.decimalPlaces}</td>
                <td className="num">{example(c)}</td>
                <td className="num">{c.sortOrder}</td>
                <td>{c.isActive ? t('common.active', 'Active') : <span className="help">{t('common.inactive', 'Inactive')}</span>}</td>
              </tr>
            ))}
            {!list.isLoading && rows.length === 0 && <tr><td colSpan={7} className="empty">{t('currencies.none', 'No currencies match.')}</td></tr>}
          </tbody>
        </table>
      </div>
      {dialog && <CurrencyDialog currency={dialog === 'new' ? null : dialog} onClose={() => setDialog(null)} onSaved={saved} />}
    </>
  );
}

/** 1234.5 as this currency shows it, from the row itself (the symbol may not be saved yet). */
function example(c: Pick<Currency, 'symbol' | 'decimalPlaces'>) {
  const number = new Intl.NumberFormat(undefined, { minimumFractionDigits: c.decimalPlaces, maximumFractionDigits: c.decimalPlaces }).format(1234.5);
  return /\p{L}$/u.test(c.symbol) ? `${c.symbol} ${number}` : `${c.symbol}${number}`;
}

/** Add a currency, or change its name, symbol, decimals, order or whether it is offered. */
function CurrencyDialog({ currency, onClose, onSaved }: { currency: Currency | null; onClose: () => void; onSaved: () => void }) {
  const t = useT();
  const [f, setF] = useState({
    code: currency?.code ?? '', name: currency?.name ?? '', symbol: currency?.symbol ?? '',
    decimalPlaces: String(currency?.decimalPlaces ?? 2), sortOrder: String(currency?.sortOrder ?? 1000), isActive: currency?.isActive ?? true,
  });
  // Suggest the name and symbol from the browser when a new code is typed (CHF → Swiss Franc, CHF).
  const suggested = useMemo(() => {
    if (currency || !CODE.test(f.code)) return null;
    try {
      const name = new Intl.DisplayNames(['en'], { type: 'currency' }).of(f.code) ?? '';
      const symbol = new Intl.NumberFormat('en', { style: 'currency', currency: f.code, currencyDisplay: 'narrowSymbol' }).formatToParts(1).find((p) => p.type === 'currency')?.value ?? '';
      return { name, symbol };
    } catch { return null; }
  }, [f.code, currency]);
  const decimals = Math.min(4, Math.max(0, Number(f.decimalPlaces) || 0));
  const symbol = (f.symbol || suggested?.symbol || '').trim();
  const save = useMutation({
    mutationFn: () => api.put(`/system/currencies/${encodeURIComponent(f.code)}`, {
      name: (f.name || suggested?.name || '').trim(), symbol, decimalPlaces: decimals,
      sortOrder: Number(f.sortOrder) || 0, isActive: f.isActive, rowVersion: currency?.rowVersion ?? null,
    }),
    onSuccess: () => onSaved(),
  });
  const valid = CODE.test(f.code) && !!(f.name || suggested?.name) && !!symbol;
  return (
    <Dialog title={currency ? t('currencies.dialogTitle', 'Currency: {{code}}', { code: currency.code }) : t('currencies.add', 'Add currency')} onClose={onClose}
      footer={<>
        <button type="button" className="btn" onClick={onClose}>{t('common.cancel', 'Cancel')}</button>
        <button type="button" className="btn primary" disabled={!valid || save.isPending} onClick={() => save.mutate()}>{save.isPending ? t('common.saving', 'Saving…') : t('common.save', 'Save')}</button>
      </>}>
      <ErrorAlert error={save.error} />
      <label className="field">
        <span className="label">{t('currencies.code', 'Code')}</span>
        <input className="input" value={f.code} disabled={!!currency} maxLength={3} placeholder="INR, USD, EUR" onChange={(e) => setF({ ...f, code: e.target.value.trim().toUpperCase() })} />
        <span className="help">{t('currencies.codeHelp', 'Three capital letters (ISO 4217).')}</span>
      </label>
      <label className="field">
        <span className="label">{t('currencies.name', 'Name')}</span>
        <input className="input" value={f.name} placeholder={suggested?.name} onChange={(e) => setF({ ...f, name: e.target.value })} />
      </label>
      <label className="field">
        <span className="label">{t('currencies.symbol', 'Symbol')}</span>
        <input className="input" value={f.symbol} maxLength={10} placeholder={suggested?.symbol} dir="auto" onChange={(e) => setF({ ...f, symbol: e.target.value })} />
        <span className="help">{t('currencies.symbolHelp', 'Shown before every amount in this currency, e.g. ₹, $, Rs or AED.')}</span>
      </label>
      <label className="field">
        <span className="label">{t('currencies.decimals', 'Decimals')}</span>
        <input className="input" type="number" min={0} max={4} value={f.decimalPlaces} onChange={(e) => setF({ ...f, decimalPlaces: e.target.value })} />
      </label>
      <label className="field">
        <span className="label">{t('common.order', 'Order')}</span>
        <input className="input" type="number" min={0} value={f.sortOrder} onChange={(e) => setF({ ...f, sortOrder: e.target.value })} />
        <span className="help">{t('currencies.orderHelp', 'Lower numbers come first in the dropdowns.')}</span>
      </label>
      <label className="check"><input type="checkbox" checked={f.isActive} onChange={(e) => setF({ ...f, isActive: e.target.checked })} />{t('currencies.active', 'Offered to users')}</label>
      {symbol && <p className="help">{t('currencies.preview', 'Amounts will show as {{example}}', { example: example({ symbol, decimalPlaces: decimals }) })}</p>}
    </Dialog>
  );
}

