import { useEffect, useRef, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useParams } from 'react-router';
import { api } from '../../api/client';
import { IssueTags, ProgressBar, auditLabel, parseList, type AuditItem, type CampaignDetails, type ScanOutcome } from '../../api/audit';
import { MasterSelect } from '../../components/SearchSelect';
import { ErrorAlert } from '../../components/ui';
import { useConditions } from '../../forms/masters';

/** Minimal typing for the browser's barcode reader (Chrome on Android and desktop; not every browser has it). */
interface DetectedCode { rawValue: string }
interface BarcodeDetectorLike { detect(source: CanvasImageSource): Promise<DetectedCode[]> }
type BarcodeDetectorCtor = new (options?: { formats?: string[] }) => BarcodeDetectorLike;
const Detector = (globalThis as unknown as { BarcodeDetector?: BarcodeDetectorCtor }).BarcodeDetector;

const OUTCOME_TEXT: Record<ScanOutcome['outcome'], string> = {
  Verified: 'Verified',
  AlreadyScanned: 'Already scanned',
  Duplicate: 'Counted as a duplicate tag',
  OutOfScope: 'Not expected in this audit',
  Unregistered: 'Not in the asset register',
};

const LOCATION_KEY = (code: string) => `ams.audit.location.${code}`;

/**
 * The auditor's scanning screen, made for a phone: a big box that takes input from a handheld scanner (which types the
 * code and presses Enter) or the keyboard, or the camera where the browser can read barcodes.
 */
export function ScanPage() {
  const { code = '' } = useParams();
  const queryClient = useQueryClient();
  const input = useRef<HTMLInputElement>(null);
  const campaign = useQuery({ queryKey: ['campaign', code], queryFn: () => api.get<CampaignDetails>(`/audit/campaigns/${encodeURIComponent(code)}`) });
  const c = campaign.data;
  const questions = parseList(c?.checklistJson);
  const [value, setValue] = useState('');
  const [location, setLocation] = useState(() => localStorage.getItem(LOCATION_KEY(code)) ?? '');
  const [condition, setCondition] = useState('GOOD');
  const conditions = useConditions();
  const [checks, setChecks] = useState<boolean[]>([]);
  const [notes, setNotes] = useState('');
  const [description, setDescription] = useState('');
  const [last, setLast] = useState<ScanOutcome | null>(null);
  const [lastCode, setLastCode] = useState('');
  const [recent, setRecent] = useState<{ outcome: ScanOutcome['outcome']; item?: AuditItem | null; code: string }[]>([]);
  const [camera, setCamera] = useState(false);

  useEffect(() => { localStorage.setItem(LOCATION_KEY(code), location); }, [code, location]);
  const checklistJson = c?.checklistJson;
  useEffect(() => { setChecks(parseList(checklistJson).map(() => true)); }, [checklistJson]);

  const scan = useMutation({
    mutationFn: (args: { code: string; confirmDuplicate?: boolean }) => api.post<ScanOutcome>(`/audit/campaigns/${encodeURIComponent(code)}/scan`, {
      code: args.code,
      condition,
      locationCode: location.trim() || null,
      notes: notes.trim() || null,
      description: description.trim() || null,
      checklist: questions.length ? questions.map((q, i) => ({ item: q, done: checks[i] ?? false })) : null,
      confirmDuplicate: args.confirmDuplicate ?? false,
    }),
    onSuccess: (r, args) => {
      setLast(r);
      setLastCode(args.code);
      if (r.outcome !== 'AlreadyScanned') {
        setRecent((list) => [{ outcome: r.outcome, item: r.item, code: args.code }, ...list].slice(0, 15));
        setNotes('');
        setDescription('');
        setCondition('Good');
        setChecks(questions.map(() => true));
        void queryClient.invalidateQueries({ queryKey: ['campaign', code] });
        if ('vibrate' in navigator) navigator.vibrate(r.outcome === 'Verified' ? 60 : [60, 80, 60]);
      }
      setValue('');
      input.current?.focus();
    },
  });

  const submit = (text: string) => {
    const t = text.trim();
    if (t && !scan.isPending) scan.mutate({ code: t });
  };

  if (campaign.isLoading) return <div className="center-page">Loading…</div>;
  if (!c) return <div className="scan-shell"><ErrorAlert error={campaign.error} /><Link to="/audits">Back to audits</Link></div>;

  const counted = c.totalItems - c.pendingItems;

  return (
    <div className="scan-shell">
      <header className="scan-top">
        <Link to={`/audits/${encodeURIComponent(c.code)}`} className="scan-back" aria-label="Back to the campaign">←</Link>
        <div>
          <div className="scan-title">{c.name}</div>
          <div className="help">{counted} of {c.totalItems} counted{c.unregisteredItems ? ` · ${c.unregisteredItems} unregistered` : ''}</div>
        </div>
      </header>
      <ProgressBar counted={counted} total={c.totalItems} />

      {!c.canCount ? (
        <div className="note">Scanning is possible only while the campaign is in progress and you are one of its auditors.</div>
      ) : (
        <>
          <MasterSelect master="locations" label="I am counting at" value={location} onChange={setLocation} />

          <form className="scan-box" onSubmit={(e) => { e.preventDefault(); submit(value); }}>
            <label className="field">
              <span className="label">Scan or type a tag or serial number</span>
              <input ref={input} className="input scan-input mono" value={value} autoFocus autoComplete="off" autoCapitalize="characters" enterKeyHint="go"
                onChange={(e) => setValue(e.target.value)} placeholder="AST-2026-00001" />
            </label>
            <div className="scan-actions">
              <button type="submit" className="btn primary" disabled={!value.trim() || scan.isPending}>Record</button>
              {Detector && <button type="button" className="btn" onClick={() => setCamera(true)}>Use camera</button>}
            </div>
          </form>

          <ErrorAlert error={scan.error} />
          {last && <ResultCard r={last} onDuplicate={() => scan.mutate({ code: lastCode, confirmDuplicate: true })} />}

          <details className="scan-more" open={questions.length > 0}>
            <summary>Condition, checklist and notes for the next scan</summary>
            <div className="segmented wrap" role="radiogroup" aria-label="Condition">
              {conditions.items.filter((x) => x.isActive).map((x) => <button key={x.code} type="button" role="radio" aria-checked={condition === x.code} className={condition === x.code ? 'on' : undefined} onClick={() => setCondition(x.code)}>{x.label}</button>)}
            </div>
            {questions.map((q, i) => (
              <label key={q} className="check big"><input type="checkbox" checked={checks[i] ?? false} onChange={(e) => setChecks(checks.map((x, j) => (j === i ? e.target.checked : x)))} /> {q}</label>
            ))}
            <label className="field"><span className="label">Notes</span><input className="input" value={notes} maxLength={1000} onChange={(e) => setNotes(e.target.value)} /></label>
            <label className="field"><span className="label">If it is not registered, what is it?</span><input className="input" value={description} maxLength={200} placeholder="For example: grey filing cabinet" onChange={(e) => setDescription(e.target.value)} /></label>
          </details>

          {recent.length > 0 && (
            <section className="stack">
              <h2 className="panel-title">This session</h2>
              <ul className="scan-recent">
                {recent.map((r, i) => (
                  <li key={i} className={`out-${r.outcome}`}>
                    <span className="mono">{r.item?.assetTag ?? r.code}</span>
                    <span>{r.item?.assetName ?? r.item?.description ?? ''}</span>
                    <span className="help">{OUTCOME_TEXT[r.outcome]}</span>
                  </li>
                ))}
              </ul>
            </section>
          )}
        </>
      )}
      {camera && Detector && <CameraReader onCode={(text) => { setCamera(false); submit(text); }} onClose={() => setCamera(false)} />}
    </div>
  );
}

function ResultCard({ r, onDuplicate }: { r: ScanOutcome; onDuplicate: () => void }) {
  const i = r.item;
  return (
    <div className={`scan-result out-${r.outcome}`} role="status" aria-live="polite">
      <div className="scan-result-head">{OUTCOME_TEXT[r.outcome]}</div>
      {i && (
        <>
          <div className="mono">{i.assetTag ?? i.scannedCode}</div>
          <div>{i.assetName ?? i.description ?? 'Not in the register'}</div>
          {i.expectedLocationName && <div className="help">Expected at {i.expectedLocationName}{i.expectedUserName ? ` with ${i.expectedUserName}` : ''}</div>}
          <div style={{ marginTop: 6 }}><IssueTags item={i} /></div>
        </>
      )}
      {r.outcome === 'AlreadyScanned' && (
        <div className="stack" style={{ marginTop: 8 }}>
          <span>Is this a second physical item carrying the same tag?</span>
          <button type="button" className="btn" onClick={onDuplicate}>Yes, count it as a duplicate</button>
        </div>
      )}
      {r.outcome === 'OutOfScope' && <div className="help">It will be listed for review as {auditLabel('OutOfScope').toLowerCase()}.</div>}
    </div>
  );
}

/** Reads one barcode or QR code from the back camera. */
function CameraReader({ onCode, onClose }: { onCode: (text: string) => void; onClose: () => void }) {
  const video = useRef<HTMLVideoElement>(null);
  const handler = useRef(onCode);
  handler.current = onCode;
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    let stream: MediaStream | null = null;
    let stopped = false;
    const detector = new Detector!({ formats: ['qr_code', 'code_128', 'code_39', 'ean_13'] });
    (async () => {
      try {
        stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: 'environment' } });
        if (!video.current) return;
        video.current.srcObject = stream;
        await video.current.play();
        while (!stopped) {
          const found = await detector.detect(video.current);
          if (found[0]?.rawValue) { handler.current(found[0].rawValue); return; }
          await new Promise((res) => setTimeout(res, 250));
        }
      } catch {
        setError('The camera could not be opened. Allow camera access, or use a scanner or the keyboard.');
      }
    })();
    return () => { stopped = true; stream?.getTracks().forEach((t) => t.stop()); };
  }, []);
  return (
    <div className="camera-overlay" role="dialog" aria-label="Camera scanner">
      {error ? <div className="note">{error}</div> : <video ref={video} className="camera-video" muted playsInline />}
      <button type="button" className="btn" onClick={onClose}>Close camera</button>
    </div>
  );
}
