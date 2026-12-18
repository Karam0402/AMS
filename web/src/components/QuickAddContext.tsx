import { createContext, useContext, type ReactNode } from 'react';
import type { MasterKind } from '../forms/masters';

/** Extra values a "new" form can start from, such as the brand already chosen when adding a model. */
export interface QuickAddPrefill {
  brandCode?: string;
  categoryCode?: string;
}

/**
 * Lets any master dropdown open that master's own "new" form as a popup. The provider (forms/QuickAdd) knows the
 * master screens; the dropdown only asks it, so components do not import pages.
 */
export interface QuickAddApi {
  canAdd: (master: MasterKind) => boolean;
  render: (master: MasterKind, prefill: QuickAddPrefill | undefined, onSaved: (code: string) => void, onClose: () => void) => ReactNode;
}

export const QuickAddContext = createContext<QuickAddApi | null>(null);

export const useQuickAdd = () => useContext(QuickAddContext);
