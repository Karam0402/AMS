import { useMemo, type ReactNode } from 'react';
import { useQuery } from '@tanstack/react-query';
import { api } from '../api/client';
import type { CategoryItem } from '../api/asset';
import type { StatusItem, StatusTypeItem } from '../api/platform';
import { useAuth } from '../auth/AuthContext';
import { QuickAddContext, type QuickAddApi, type QuickAddPrefill } from '../components/QuickAddContext';
import type { MasterKind } from './masters';
import { BRAND_MANAGE, BrandDialog, ModelDialog } from '../pages/admin/BrandModelScreens';
import { CategoryDialog } from '../pages/admin/CategoriesScreen';
import { CONDITION_MANAGE, ConditionDialog } from '../pages/admin/ConditionsScreen';
import { NodeDrawer } from '../pages/admin/OrganizationPage';
import { StatusDialog } from '../pages/admin/StatusesScreen';
import { VENDOR_MANAGE, VendorDialog } from '../pages/admin/VendorsScreen';

/** Who may add to each master; the + button is shown only to them. Same permissions as the master screens. */
export const QUICK_ADD_PERMISSION: Record<MasterKind, string> = {
  categories: 'Asset.Masters.Manage',
  vendors: VENDOR_MANAGE,
  statuses: 'Platform.Organization.Manage',
  locations: 'Platform.Organization.Manage',
  departments: 'Platform.Organization.Manage',
  brands: BRAND_MANAGE,
  models: BRAND_MANAGE,
  conditions: CONDITION_MANAGE,
};

/** Gives every master dropdown in the app its "+" popup (shown only to users who may add to that master). */
export function QuickAddProvider({ children }: { children: ReactNode }) {
  const { can } = useAuth();
  const value = useMemo<QuickAddApi>(() => ({
    canAdd: (master) => can(QUICK_ADD_PERMISSION[master]),
    render: (master, prefill, onSaved, onClose) => <QuickAddDialog master={master} context={prefill} onSaved={onSaved} onClose={onClose} />,
  }), [can]);
  return <QuickAddContext.Provider value={value}>{children}</QuickAddContext.Provider>;
}

/**
 * The master's own "new" form, opened as a popup over the asset form. On save the new code is handed back so the
 * dropdown can select it; the master lists are refreshed by the dialog itself.
 */
function QuickAddDialog({ master, context, onSaved, onClose }: { master: MasterKind; context?: QuickAddPrefill; onSaved: (code: string) => void; onClose: () => void }) {
  switch (master) {
    case 'categories': return <QuickCategory onSaved={onSaved} onClose={onClose} />;
    case 'statuses': return <QuickStatus onSaved={onSaved} onClose={onClose} />;
    case 'vendors': return <VendorDialog item={null} onSaved={onSaved} onClose={onClose} />;
    case 'brands': return <BrandDialog item={null} onSaved={onSaved} onClose={onClose} />;
    case 'models': return <ModelDialog item={null} brandCode={context?.brandCode} categoryCode={context?.categoryCode} onSaved={onSaved} onClose={onClose} />;
    case 'conditions': return <ConditionDialog item={null} onSaved={onSaved} onClose={onClose} />;
    case 'locations':
    case 'departments': return <NodeDrawer master={master} code={null} parent={null} canManage onSaved={onSaved} onClose={onClose} />;
  }
}

function QuickCategory({ onSaved, onClose }: { onSaved: (code: string) => void; onClose: () => void }) {
  const list = useQuery({ queryKey: ['asset-categories', false], queryFn: () => api.get<CategoryItem[]>('/asset/categories?includeInactive=false') });
  if (!list.data) return null;
  return <CategoryDialog item={null} all={list.data} onSaved={onSaved} onClose={onClose} />;
}

function QuickStatus({ onSaved, onClose }: { onSaved: (code: string) => void; onClose: () => void }) {
  const types = useQuery({ queryKey: ['status-types'], queryFn: () => api.get<StatusTypeItem[]>('/platform/status-types') });
  const list = useQuery({ queryKey: ['statuses', false], queryFn: () => api.get<StatusItem[]>('/platform/statuses?includeInactive=false') });
  if (!types.data || !list.data) return null;
  // Discarded statuses are set from the asset page (Change status / Dispose), so the asset form only adds the others.
  const usable = types.data.filter((t) => t.name !== 'Discarded');
  return <StatusDialog item={null} all={list.data.filter((s) => usable.some((t) => t.code === s.statusTypeCode))} types={usable} canManage onSaved={onSaved} onClose={onClose} />;
}
