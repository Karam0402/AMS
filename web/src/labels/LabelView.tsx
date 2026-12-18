import { useMemo, type CSSProperties, type PointerEvent as ReactPointerEvent } from 'react';
import { toSVG } from 'bwip-js/browser';
import { resolveText, type LabelElement } from './model';
import { useCompanyLogo } from '../api/logo';
import { useT } from '../i18n';

/*
  Draws one label at its real size in millimetres. The designer scales it with a CSS transform; printing uses it as is.
  Barcodes and QR codes are drawn as SVG by bwip-js, so they stay sharp on any printer.
*/

const svgCache = new Map<string, string>();

function codeSvg(bcid: string, text: string, opts: { showText?: boolean; ecc?: string }): string {
  const key = `${bcid}|${opts.showText ? 1 : 0}|${opts.ecc ?? ''}|${text}`;
  const hit = svgCache.get(key);
  if (hit !== undefined) return hit;
  let svg: string;
  try {
    svg = toSVG({
      bcid, text, scale: 2,
      ...(bcid === 'qrcode' ? { eclevel: opts.ecc ?? 'M' } : {}),
      ...(opts.showText && !['qrcode', 'datamatrix', 'pdf417'].includes(bcid) ? { includetext: true, textxalign: 'center' } : {}),
    });
  } catch {
    svg = '';
  }
  if (svgCache.size > 500) svgCache.clear();
  svgCache.set(key, svg);
  return svg;
}

/** The SVG made to fill its box: 1D barcodes stretch, 2D codes keep their shape. */
function fit(svg: string, stretch: boolean): string {
  return svg.replace(/<svg([^>]*)>/, (_m, attrs: string) =>
    `<svg${attrs.replace(/\s(width|height)="[^"]*"/g, '')} width="100%" height="100%" preserveAspectRatio="${stretch ? 'none' : 'xMidYMid meet'}">`);
}

function CodeBox({ el, values }: { el: LabelElement; values: Record<string, string> }) {
  const text = resolveText(el.text, values);
  const bcid = el.type === 'qr' ? 'qrcode' : (el.barcodeType ?? 'code128');
  const svg = useMemo(() => (text ? codeSvg(bcid, text, { showText: el.showText, ecc: el.ecc }) : ''), [bcid, text, el.showText, el.ecc]);
  if (!text) return <div className="lbl-missing">No data</div>;
  if (!svg) return <div className="lbl-missing">Can't make this code from “{text.slice(0, 24)}”</div>;
  const stretch = el.type === 'barcode' && !['datamatrix'].includes(bcid);
  // The SVG comes from bwip-js and holds only shapes drawn from our own data.
  return <div className="lbl-code" dangerouslySetInnerHTML={{ __html: fit(svg, stretch) }} />;
}

/** The organisation's logo from Organisation settings; a placeholder until one is set. */
function CompanyLogoBox() {
  const t = useT();
  const logo = useCompanyLogo();
  return logo ? <img className="lbl-img" src={logo} alt="" /> : <div className="lbl-missing">{t('labels.noCompanyLogo', 'No company logo set')}</div>;
}

export function ElementView({ el, values }: { el: LabelElement; values: Record<string, string> }) {
  switch (el.type) {
    case 'text':
      return (
        <div className="lbl-text" style={{ fontSize: `${el.fontSize ?? 9}pt`, fontWeight: el.bold ? 700 : 400, fontStyle: el.italic ? 'italic' : 'normal', textAlign: el.align ?? 'left' }}>
          {resolveText(el.text, values)}
        </div>
      );
    case 'barcode':
    case 'qr':
      return <CodeBox el={el} values={values} />;
    case 'image':
      return el.companyLogo ? <CompanyLogoBox /> : el.src ? <img className="lbl-img" src={el.src} alt="" /> : <div className="lbl-missing">Logo</div>;
    case 'line':
      return <div style={{ position: 'absolute', left: 0, right: 0, top: '50%', borderTop: `${el.stroke ?? 0.3}mm solid #000`, transform: 'translateY(-50%)' }} />;
    case 'box':
      return <div style={{ position: 'absolute', inset: 0, border: `${el.stroke ?? 0.3}mm solid #000` }} />;
  }
}

export function LabelView({ width, height, elements, values, selected, onPointerDown, className, style }: {
  width: number; height: number; elements: LabelElement[]; values: Record<string, string>;
  selected?: string | null; onPointerDown?: (e: ReactPointerEvent, id: string, handle: boolean) => void; className?: string; style?: CSSProperties;
}) {
  return (
    <div className={`lbl ${className ?? ''}`} style={{ width: `${width}mm`, height: `${height}mm`, ...style }}>
      {elements.map((el) => (
        <div key={el.id} className={`lbl-el${selected === el.id ? ' sel' : ''}`}
          style={{ left: `${el.x}mm`, top: `${el.y}mm`, width: `${el.w}mm`, height: `${Math.max(el.h, 0.2)}mm` }}
          onPointerDown={onPointerDown ? (e) => onPointerDown(e, el.id, false) : undefined}>
          <ElementView el={el} values={values} />
          {selected === el.id && onPointerDown && <span className="lbl-handle" onPointerDown={(e) => { e.stopPropagation(); onPointerDown(e, el.id, true); }} />}
        </div>
      ))}
    </div>
  );
}
