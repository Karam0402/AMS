import { useEffect, useMemo, useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api, upload } from '../../api/client';
import { DISPOSAL_METHODS, StatusChip, type AssetListItem } from '../../api/asset';
import { useAuth } from '../../auth/AuthContext';
import { BulkOutcomeView, SkippedList, splitEligible, type BulkOutcome } from '../../components/BulkSelect';
import { DepartmentUserSelect, UsersMultiSelect } from '../../components/DepartmentUserSelect';
import { MasterSelect, SearchSelect } from '../../components/SearchSelect';
import { Dialog, ErrorAlert } from '../../components/ui';
import { MASTER_LISTS, useLookupList } from '../../forms/masters';
import { useT } from '../../i18n';

const MAX_FILE = 20 * 1024 * 1024;

/** The asset register's bulk steps that change assets (labels need no dialog). */
export type BulkAssetAction = 'Allocate' | 'Transfer' | 'Dispose';

interface BulkMoveResult { succeeded: number; failed: number; items: { assetTag: string; ok: boolean; code?: string | null; message?: string | null; status?: string | null }[] }

type T = ReturnType<typeof useT>;

/**
  Why an asset cannot take a bulk step, or null when it can. Mirrors the lifecycle in Asset.usp_Asset_Move (which
  checks again for every asset and reports anything this misses).
*/
export function bulkSkipReason(action: BulkAssetAction, a: AssetListItem, t: T, toPerson = false): string | null {
  if (a.status === 'Disposed') return t('bulk.asset.disposed', 'Already disposed.');
  if (action === 'Allocate' && a.status !== 'InStore') return t('bulk.asset.allotInStore', 'Only an asset in store can be allotted.');
  if (action === 'Transfer') {
    if (a.status !== 'InStore' && a.status !== 'Allocated') return t('bulk.asset.transferState', 'Only an asset in store or allotted can be transferred.');
    if (toPerson && a.status === 'InStore') return t('bulk.asset.allotFirst', 'Allot it before transferring it to a person.');
  }
  if (action === 'Dispose' && a.status === 'Allocated') return t('bulk.asset.returnFirst', 'Return it to store before disposing of it.');
  return null;
}

/**
  Allot, transfer or dispose of many assets in one go, with the same fields as the single-asset dialog (Person,
  Transfer status, Vendor, Condition, Person CC, files). Assets the step does not fit are listed and skipped; the
  server saves each of the rest on its own and reports any it could not save.
*/
export function BulkMoveDialog({ action, assets: picked, onClose, onDone }: { action: BulkAssetAction; assets: AssetListItem[]; onClose: () => void; onDone: (savedTags: string[]) => void }) {
  const t = useT();
  const { can } = useAuth();
  // The assets as they were when the dialog opened: the grid reloads after saving, and the report must describe this run.
  const [assets] = useState(picked);
  const queryClient = useQueryClient();
  const moving = action !== 'Dispose';
  const [userName, setUserName] = useState('');
  const [locationCode, setLocationCode] = useState('');
  const [departmentCode, setDepartmentCode] = useState('');
  const [condition, setCondition] = useState('');
  const [effectiveDate, setEffectiveDate] = useState(new Date().toISOString().slice(0, 10));
  const [remarks, setRemarks] = useState('');
  const [vendorCode, setVendorCode] = useState('');
  const [ccUsers, setCcUsers] = useState<string[]>([]);
  const [files, setFiles] = useState<File[]>([]);
  const [tooBig, setTooBig] = useState<string | null>(null);
  const [disposalMethod, setDisposalMethod] = useState('');
  const [disposalValue, setDisposalValue] = useState('');
  const [confirmDispose, setConfirmDispose] = useState(false);
  const [outcome, setOutcome] = useState<BulkOutcome | null>(null);
  const [uploadFailures, setUploadFailures] = useState<{ key: string; reason: string }[]>([]);
  const canAttach = moving && can('Asset.Assets.Manage');

  const { eligible, skipped } = useMemo(
    () => splitEligible(assets, (a) => bulkSkipReason(action, a, t, action === 'Transfer' && !!userName.trim())),
    [assets, action, t, userName],
  );

  // Transfer status: from the Status master, of the type the assets land in (with a person: allotted; in store:
  // unallotted). A transfer of assets in different states keeps each one's status type, so then it is optional.
  const statusType = action === 'Allocate' ? 'Allotted'
    : eligible.length && eligible.every((a) => a.status === 'Allocated') ? 'Allotted'
    : eligible.length && eligible.every((a) => a.status === 'InStore') ? 'Unallotted'
    : null;
  const statuses = useLookupList(MASTER_LISTS.statuses);
  const statusItems = useMemo(() => (statusType ? (statuses.data ?? []).filter((s) => s.isActive && s.hint?.startsWith(statusType)) : []), [statuses.data, statusType]);
  const [transferStatus, setTransferStatus] = useState('');
  useEffect(() => {
    if (!moving || !statusItems.length) { if (!statusType) setTransferStatus(''); return; }
    if (statusItems.some((s) => s.code === transferStatus)) return;
    const common = eligible[0]?.statusCode && eligible.every((a) => a.statusCode === eligible[0]!.statusCode) ? eligible[0]!.statusCode : null;
    setTransferStatus(statusItems.find((s) => s.code === common)?.code ?? statusItems[0]!.code);
  }, [moving, statusItems, statusType, transferStatus, eligible]);

  const run = useMutation({
    mutationFn: async () => {
      const route = action === 'Allocate' ? 'allocate' : action === 'Transfer' ? 'transfer' : 'dispose';
      const result = await api.post<BulkMoveResult>(`/asset/assets/bulk/${route}`, {
        assetTags: eligible.map((a) => a.assetTag),
        userName: moving ? userName.trim() || null : null,
        locationCode: moving ? locationCode || null : null,
        departmentCode: moving ? departmentCode || null : null,
        condition: moving ? condition || null : null,
        effectiveDate,
        remarks: remarks.trim() || null,
        disposalMethod: action === 'Dispose' ? disposalMethod : null,
        disposalValue: action === 'Dispose' && disposalValue.trim() !== '' ? Number(disposalValue) : null,
        statusCode: moving ? transferStatus || null : null,
        vendorCode: moving ? vendorCode || null : null,
        ccUserNames: moving && ccUsers.length ? ccUsers : null,
      });
      // The moves are saved; the files go to every asset that moved (its Files tab).
      const failedUploads: { key: string; reason: string }[] = [];
      if (canAttach && files.length) {
        for (const item of result.items.filter((i) => i.ok)) {
          for (const file of files) {
            try {
              await upload(`/asset/assets/${encodeURIComponent(item.assetTag)}/documents`, file, { category: 'Document' });
            } catch (e) {
              failedUploads.push({ key: item.assetTag, reason: t('bulk.asset.uploadFailed', 'Saved, but {{name}} was not attached: {{error}}', { name: file.name, error: e instanceof Error ? e.message : String(e) }) });
            }
          }
        }
      }
      return { result, failedUploads };
    },
    onSuccess: async ({ result, failedUploads }) => {
      setOutcome({ succeeded: result.succeeded, failed: result.failed, items: result.items.map((i) => ({ key: i.assetTag, ok: i.ok, message: i.message })) });
      setUploadFailures(failedUploads);
      await queryClient.invalidateQueries({ queryKey: ['assets'] });
      for (const i of result.items.filter((x) => x.ok)) {
        void queryClient.invalidateQueries({ queryKey: ['asset', i.assetTag] });
        void queryClient.invalidateQueries({ queryKey: ['asset-history', i.assetTag] });
      }
    },
  });

  const target = !!(userName.trim() || locationCode || departmentCode);
  const ready = !!eligible.length && (
    action === 'Allocate' ? target && !!transferStatus
    : action === 'Transfer' ? (target || !!transferStatus) && (!statusType || !!transferStatus)
    : !!disposalMethod && confirmDispose);

  const titles: Record<BulkAssetAction, string> = {
    Allocate: t('bulk.asset.allotTitle', 'Allot {{count}} assets', { count: eligible.length }),
    Transfer: t('bulk.asset.transferTitle', 'Transfer {{count}} assets', { count: eligible.length }),
    Dispose: t('bulk.asset.disposeTitle', 'Dispose of {{count}} assets', { count: eligible.length }),
  };
  const verb: Record<BulkAssetAction, string> = {
    Allocate: t('bulk.asset.allotN', 'Allot {{count}}', { count: eligible.length }),
    Transfer: t('bulk.asset.transferN', 'Transfer {{count}}', { count: eligible.length }),
    Dispose: t('bulk.asset.disposeN', 'Dispose of {{count}}', { count: eligible.length }),
  };

  if (outcome) {
    const close = () => onDone(outcome.items.filter((i) => i.ok).map((i) => i.key));
    return (
      <Dialog title={titles[action]} onClose={close} footer={<button type="button" className="btn primary" onClick={close}>{t('common.done', 'Done')}</button>}>
        <BulkOutcomeView outcome={outcome} skipped={[...skipped.map((s) => ({ key: s.item.assetTag, reason: s.reason })), ...uploadFailures]} />
      </Dialog>
    );
  }

  return (
    <Dialog
      title={titles[action]}
      onClose={onClose}
      variant="wide"
      footer={<><button type="button" className="btn" onClick={onClose}>{t('common.cancel', 'Cancel')}</button><button type="button" className={action === 'Dispose' ? 'btn danger' : 'btn primary'} disabled={!ready || run.isPending} onClick={() => run.mutate()}>{run.isPending ? t('common.saving', 'Saving…') : verb[action]}</button></>}
    >
      <ErrorAlert error={run.error} />
      <p className="help">
        {action === 'Allocate' && t('bulk.asset.allotHelp', 'Give every selected asset to the same person, location or department.')}
        {action === 'Transfer' && t('bulk.asset.transferHelp', 'Change only what moves. Fields left empty stay as they are on each asset.')}
        {action === 'Dispose' && t('bulk.asset.disposeHelp', 'Every selected asset is disposed of the same way. This cannot be undone.')}
      </p>
      <details className="bulk-skipped bulk-picked" open={eligible.length <= 6}>
        <summary>{t('bulk.asset.willChange', '{{count}} will change', { count: eligible.length })}</summary>
        <ul>{eligible.map((a) => <li key={a.assetTag}><span className="num">{a.assetTag}</span> {a.name} <StatusChip status={a.status} name={a.statusName} /></li>)}</ul>
      </details>
      <SkippedList skipped={skipped} label={(a) => <><span className="num">{a.assetTag}</span> {a.name}</>} />

      {moving && <DepartmentUserSelect label={t('asset.move.person', 'Person')} atMyLocation value={userName} onChange={setUserName} emptyLabel={t('asset.move.nobody', 'Nobody')} placeholder={t('asset.move.personPlaceholder', 'Choose a user')} />}
      {moving && (
        <div className="row2">
          <MasterSelect canAdd master="locations" label={t('asset.move.location', 'Location')} value={locationCode} onChange={setLocationCode} />
          <MasterSelect canAdd master="departments" label={t('asset.move.department', 'Department')} value={departmentCode} onChange={setDepartmentCode} />
        </div>
      )}
      {moving && (
        <div className="row2">
          {statusType ? (
            <div className="field">
              <span className="label">{t('asset.move.transferStatus', 'Transfer status')}<span className="req">*</span></span>
              <SearchSelect items={statusItems} loading={statuses.isLoading} value={transferStatus} onChange={setTransferStatus} placeholder={t('asset.move.chooseStatus', 'Choose a status')} invalid={!statuses.isLoading && !transferStatus} />
            </div>
          ) : (
            <div className="field">
              <span className="label">{t('asset.move.transferStatus', 'Transfer status')}</span>
              <span className="help">{t('bulk.asset.mixedStatus', 'The selected assets are in different states, so each keeps its status. Select assets in one state to set a transfer status.')}</span>
            </div>
          )}
          <MasterSelect canAdd master="vendors" label={t('asset.move.vendor', 'Vendor')} value={vendorCode} onChange={setVendorCode} />
        </div>
      )}
      {action === 'Dispose' && (
        <div className="row2">
          <label className="field">
            <span className="label">{t('bulk.asset.how', 'How')}<span className="req">*</span></span>
            <select className="select" value={disposalMethod} onChange={(e) => setDisposalMethod(e.target.value)}>
              <option value="">{t('common.choose', 'Choose')}</option>
              {DISPOSAL_METHODS.map((m) => <option key={m.code} value={m.code}>{m.label}</option>)}
            </select>
          </label>
          <label className="field"><span className="label">{t('bulk.asset.valueEach', 'Value received (each)')}</span><input className="input" type="number" min={0} value={disposalValue} onChange={(e) => setDisposalValue(e.target.value)} /></label>
        </div>
      )}
      <div className="row2">
        {moving && <MasterSelect master="conditions" label={t('asset.move.condition', 'Condition')} value={condition} onChange={setCondition} emptyLabel={t('bulk.asset.conditionUnchanged', 'Unchanged')} />}
        <label className="field"><span className="label">{t('asset.move.effectiveDate', 'Effective date')}</span><input className="input" type="date" value={effectiveDate} max={new Date().toISOString().slice(0, 10)} onChange={(e) => setEffectiveDate(e.target.value)} /></label>
      </div>
      {moving && (
        <UsersMultiSelect label={t('asset.move.personCc', 'Person CC')} value={ccUsers} onChange={setCcUsers} placeholder={t('asset.move.ccPlaceholder', 'Select one or more people')}
          help={t('bulk.asset.ccHelp', 'An email about each asset goes to the people in CC.')} />
      )}
      {canAttach && (
        <div className="field">
          <span className="label">{t('asset.move.files', 'Upload files')}</span>
          <div className="move-files">
            <label className="btn">
              {t('asset.move.attach', 'Attach files')}
              <input type="file" multiple hidden onChange={(e) => {
                const picked = [...(e.target.files ?? [])];
                e.target.value = '';
                const big = picked.find((f) => f.size > MAX_FILE);
                setTooBig(big ? t('asset.move.fileTooBig', '{{name}} is larger than 20 MB.', { name: big.name }) : null);
                setFiles([...files, ...picked.filter((f) => f.size <= MAX_FILE)]);
              }} />
            </label>
            <span className="help">{t('bulk.asset.filesHelp', 'Added to every asset that moves, under Files.')}</span>
          </div>
          {tooBig && <span className="error-text">{tooBig}</span>}
          {files.length > 0 && (
            <ul className="af-filelist">
              {files.map((file, i) => (
                <li key={`${file.name}-${i}`}>{file.name} <span className="help">({Math.ceil(file.size / 1024)} KB)</span> <button type="button" className="link" onClick={() => setFiles(files.filter((_, j) => j !== i))}>{t('common.remove', 'Remove')}</button></li>
              ))}
            </ul>
          )}
        </div>
      )}
      <label className="field"><span className="label">{t('asset.move.remarks', 'Remarks')}</span><textarea className="textarea" value={remarks} maxLength={500} onChange={(e) => setRemarks(e.target.value)} /></label>
      {action === 'Dispose' && <label className="check"><input type="checkbox" checked={confirmDispose} onChange={(e) => setConfirmDispose(e.target.checked)} /> {t('bulk.asset.confirmDispose', 'I understand disposed assets cannot be changed again.')}</label>}
    </Dialog>
  );
}
