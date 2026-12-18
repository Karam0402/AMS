import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router';
import { api } from '../../api/client';
import { CampaignChip, auditLabel, issues, type AssetAuditHistoryItem } from '../../api/audit';
import { localTime } from '../../api/platform';
import { ErrorAlert } from '../../components/ui';
import { useConditions } from '../../forms/masters';

/** Where the asset was found in each audit it was part of. */
export function AssetAudits({ tag }: { tag: string }) {
  const { label: conditionLabel } = useConditions();
  const history = useQuery({ queryKey: ['asset-audits', tag], queryFn: () => api.get<AssetAuditHistoryItem[]>(`/audit/assets/${encodeURIComponent(tag)}/history`) });
  return (
    <div className="panel">
      <ErrorAlert error={history.error} />
      {history.data?.length === 0 && <p className="help">This asset has not been part of an audit yet.</p>}
      {!!history.data?.length && (
        <table className="t">
          <thead><tr><th>Campaign</th><th>Result</th><th>Found at</th><th>Condition</th><th>Scanned</th><th>Reconciliation</th></tr></thead>
          <tbody>
            {history.data.map((h) => {
              const list = issues(h);
              return (
                <tr key={h.code}>
                  <td><Link to={`/audits/${encodeURIComponent(h.code)}`}>{h.name}</Link><div className="help"><CampaignChip status={h.status} /></div></td>
                  <td>{h.result === 'Pending' ? <span className="help">Not yet found</span> : list.length ? <span className="tags">{list.map((k) => <span key={k} className="chip audit-issue">{auditLabel(k)}</span>)}</span> : <span className="chip audit-ok">Verified</span>}</td>
                  <td>{h.foundLocationName ?? '–'}</td>
                  <td>{h.condition ? conditionLabel(h.condition) : '–'}</td>
                  <td>{h.scannedByName ?? '–'}{h.scannedAt && <div className="help">{localTime(h.scannedAt)}</div>}</td>
                  <td>{h.resolution ? auditLabel(h.resolution) : '–'}</td>
                </tr>
              );
            })}
          </tbody>
        </table>
      )}
    </div>
  );
}
