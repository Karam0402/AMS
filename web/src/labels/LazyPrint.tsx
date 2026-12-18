import { Suspense, lazy, type ComponentProps } from 'react';
import type { PrintLabelsDialog as Dialog } from './PrintLabels';

/** The print dialog, loaded on first use: the barcode library is large, and most visits to a list never print. */
const Inner = lazy(() => import('./PrintLabels').then((m) => ({ default: m.PrintLabelsDialog })));

export function PrintLabelsDialog(props: ComponentProps<typeof Dialog>) {
  return <Suspense fallback={null}><Inner {...props} /></Suspense>;
}
