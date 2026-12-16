import { useState, type ReactNode } from 'react';

/*
  Small, dependency-free charts for dashboards. One axis each, thin marks, recessive grid, a hover tooltip on every
  mark, and a table view behind every chart so values are never colour-only. Series colours come from CSS roles
  (--series-1, --series-2) defined in styles.css; single-series charts use the brand accent.
*/

const fmt = (n: number) => n.toLocaleString(undefined, { maximumFractionDigits: 1 });

/** A panel with a title and a "Table" toggle that swaps the chart for its data. */
export function ChartCard({ title, sub, table, children }: { title: string; sub?: string; table: { head: string[]; rows: (string | number)[][] }; children: ReactNode }) {
  const [asTable, setAsTable] = useState(false);
  return (
    <section className="panel chart-card">
      <div className="chart-head">
        <div>
          <h2 className="panel-title">{title}</h2>
          {sub && <p className="help" style={{ margin: 0 }}>{sub}</p>}
        </div>
        <button type="button" className="btn small" aria-pressed={asTable} onClick={() => setAsTable(!asTable)}>{asTable ? 'Chart' : 'Table'}</button>
      </div>
      {asTable ? (
        <table className="t">
          <thead><tr>{table.head.map((h, i) => <th key={h} style={i > 0 ? { textAlign: 'right' } : undefined}>{h}</th>)}</tr></thead>
          <tbody>{table.rows.map((r, i) => <tr key={i}>{r.map((c, j) => <td key={j} style={j > 0 ? { textAlign: 'right' } : undefined}>{typeof c === 'number' ? fmt(c) : c}</td>)}</tr>)}</tbody>
        </table>
      ) : children}
    </section>
  );
}

/** Horizontal bars for a ranked list (one series). Labels and values are text, the bar carries magnitude. */
export function BarList({ items, format = fmt, onPick }: { items: { label: string; value: number; key?: string }[]; format?: (n: number) => string; onPick?: (key: string) => void }) {
  const max = Math.max(1, ...items.map((i) => i.value));
  if (items.length === 0) return <p className="help">No data yet.</p>;
  return (
    <ul className="barlist">
      {items.map((i) => {
        const body = (
          <>
            <span className="barlist-label">{i.label}</span>
            <span className="barlist-track"><span className="barlist-fill" style={{ width: `${Math.max(1, (100 * i.value) / max)}%` }} /></span>
            <span className="barlist-value num">{format(i.value)}</span>
          </>
        );
        return (
          <li key={i.key ?? i.label} title={`${i.label}: ${format(i.value)}`}>
            {onPick ? <button type="button" className="barlist-row" onClick={() => onPick(i.key ?? i.label)}>{body}</button> : <div className="barlist-row">{body}</div>}
          </li>
        );
      })}
    </ul>
  );
}

const W = 640;
const H = 220;
const PAD = { l: 48, r: 12, t: 12, b: 28 };

function ticks(max: number): number[] {
  if (max <= 0) return [0, 1];
  const step = Math.pow(10, Math.floor(Math.log10(max)));
  const nice = [1, 2, 2.5, 5, 10].map((m) => m * step).find((s) => max / s <= 5) ?? step * 10;
  const out: number[] = [];
  for (let v = 0; v <= max + nice * 0.001; v += nice) out.push(v);
  if (out[out.length - 1]! < max) out.push(out[out.length - 1]! + nice);
  return out;
}

const short = (n: number) => (n >= 1_000_000 ? `${fmt(n / 1_000_000)}M` : n >= 1000 ? `${fmt(n / 1000)}k` : fmt(n));

/** Columns over time, one series. Hover shows the exact value. */
export function ColumnChart({ labels, values, format = fmt, label }: { labels: string[]; values: number[]; format?: (n: number) => string; label: string }) {
  const [hover, setHover] = useState<number | null>(null);
  const t = ticks(Math.max(0, ...values));
  const top = t[t.length - 1]!;
  const iw = W - PAD.l - PAD.r;
  const ih = H - PAD.t - PAD.b;
  const slot = iw / Math.max(1, values.length);
  const bw = Math.min(28, slot * 0.6);
  const y = (v: number) => PAD.t + ih - (ih * v) / top;
  return (
    <div className="chart">
      <svg viewBox={`0 0 ${W} ${H}`} role="img" aria-label={label}>
        {t.map((v) => <g key={v}><line x1={PAD.l} x2={W - PAD.r} y1={y(v)} y2={y(v)} className="grid" /><text x={PAD.l - 6} y={y(v) + 4} className="axis" textAnchor="end">{short(v)}</text></g>)}
        {values.map((v, i) => {
          const x = PAD.l + slot * i + (slot - bw) / 2;
          const h = Math.max(v > 0 ? 2 : 0, y(0) - y(v));
          return (
            <g key={i} onMouseEnter={() => setHover(i)} onMouseLeave={() => setHover(null)}>
              <rect x={PAD.l + slot * i} y={PAD.t} width={slot} height={ih} fill="transparent" />
              {h > 0 && <path d={`M${x},${y(0)} v${-(h - 4)} q0,-4 4,-4 h${bw - 8} q4,0 4,4 v${h - 4} z`} className={hover === i ? 'col on' : 'col'} />}
              {(i % Math.ceil(values.length / 12) === 0) && <text x={x + bw / 2} y={H - 8} className="axis" textAnchor="middle">{labels[i]}</text>}
            </g>
          );
        })}
      </svg>
      {hover !== null && (
        <div className="tip" style={{ left: `${((PAD.l + slot * hover + slot / 2) / W) * 100}%` }}>
          <strong>{labels[hover]}</strong><span>{format(values[hover]!)}</span>
        </div>
      )}
    </div>
  );
}

/** Two or more lines on one axis, with a legend, end labels and a crosshair tooltip. */
export function LineChart({ labels, series, label }: { labels: string[]; series: { name: string; values: number[] }[]; label: string }) {
  const [hover, setHover] = useState<number | null>(null);
  const t = ticks(Math.max(0, ...series.flatMap((s) => s.values)));
  const top = t[t.length - 1]!;
  const iw = W - PAD.l - PAD.r - 70;
  const ih = H - PAD.t - PAD.b;
  const x = (i: number) => PAD.l + (labels.length <= 1 ? iw / 2 : (iw * i) / (labels.length - 1));
  const y = (v: number) => PAD.t + ih - (ih * v) / top;
  return (
    <div className="chart">
      <div className="legend">{series.map((s, k) => <span key={s.name}><i className={`swatch s${k + 1}`} />{s.name}</span>)}</div>
      <svg viewBox={`0 0 ${W} ${H}`} role="img" aria-label={label} onMouseLeave={() => setHover(null)}>
        {t.map((v) => <g key={v}><line x1={PAD.l} x2={PAD.l + iw} y1={y(v)} y2={y(v)} className="grid" /><text x={PAD.l - 6} y={y(v) + 4} className="axis" textAnchor="end">{short(v)}</text></g>)}
        {labels.map((l, i) => (i % Math.ceil(labels.length / 12) === 0) && <text key={l} x={x(i)} y={H - 8} className="axis" textAnchor="middle">{l}</text>)}
        {hover !== null && <line x1={x(hover)} x2={x(hover)} y1={PAD.t} y2={PAD.t + ih} className="crosshair" />}
        {series.map((s, k) => (
          <g key={s.name} className={`line s${k + 1}`}>
            <polyline points={s.values.map((v, i) => `${x(i)},${y(v)}`).join(' ')} />
            {hover !== null && <circle cx={x(hover)} cy={y(s.values[hover] ?? 0)} r={4} />}
            <text x={x(s.values.length - 1) + 8} y={y(s.values[s.values.length - 1] ?? 0) + 4 + (k === 0 ? -6 : 6)} className="end-label">{s.name}</text>
          </g>
        ))}
        {labels.map((_, i) => (
          <rect key={i} x={x(i) - iw / Math.max(1, labels.length - 1) / 2} y={PAD.t} width={iw / Math.max(1, labels.length - 1)} height={ih} fill="transparent" onMouseEnter={() => setHover(i)} />
        ))}
      </svg>
      {hover !== null && (
        <div className="tip" style={{ left: `${(x(hover) / W) * 100}%` }}>
          <strong>{labels[hover]}</strong>
          {series.map((s, k) => <span key={s.name}><i className={`swatch s${k + 1}`} />{s.name}: {fmt(s.values[hover] ?? 0)}</span>)}
        </div>
      )}
    </div>
  );
}
