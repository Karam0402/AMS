import { useEffect, useRef, useState } from 'react';
import QRCode from 'qrcode';
import JsBarcode from 'jsbarcode';
import type { AssetDetails } from '../../api/asset';
import { Dialog } from '../../components/ui';

/**
 * A printable asset label with a QR code and a Code 128 barcode. The QR code holds the asset page address, so a
 * phone camera opens the asset directly; the barcode holds the tag for handheld scanners used in audits.
 */
export function AssetLabelDialog({ asset, tenantName, onClose }: { asset: AssetDetails; tenantName: string; onClose: () => void }) {
  const [qr, setQr] = useState<string>('');
  const bar = useRef<SVGSVGElement>(null);
  const url = `${window.location.origin}/assets/${encodeURIComponent(asset.assetTag)}`;

  useEffect(() => {
    void QRCode.toDataURL(url, { margin: 1, width: 220, errorCorrectionLevel: 'M' }).then(setQr);
    if (bar.current) JsBarcode(bar.current, asset.assetTag, { format: 'CODE128', height: 48, width: 1.6, fontSize: 13, margin: 0 });
  }, [url, asset.assetTag]);

  // Print CSS (styles.css, @media print) hides everything except the label, so no pop-up window or inline script is needed.
  const print = () => window.print();

  return (
    <Dialog title="Asset label" onClose={onClose} footer={<><button type="button" className="btn" onClick={onClose}>Close</button><button type="button" className="btn primary" disabled={!qr} onClick={print}>Print label</button></>}>
      <div className="label-preview">
        <div id="asset-label" className="asset-label">
          {qr && <img src={qr} alt={`QR code for ${asset.assetTag}`} />}
          <div>
            <div className="org">{tenantName}</div>
            <div className="name">{asset.name}</div>
            <svg ref={bar} role="img" aria-label={`Barcode ${asset.assetTag}`} />
          </div>
        </div>
      </div>
      <p className="help">Sized for 70 × 40 mm label stock. Scanning the QR code with a phone opens this asset; the barcode holds the asset tag.</p>
    </Dialog>
  );
}
