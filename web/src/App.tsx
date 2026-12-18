import { Suspense, lazy } from 'react';
import { BrowserRouter, Navigate, Route, Routes } from 'react-router';
import { useAuth } from './auth/AuthContext';
import { SCREENS } from './api/regional';
import { Layout } from './components/Layout';
import { LoginPage } from './pages/LoginPage';
import { useT } from './i18n';
import { ChangePasswordPage } from './pages/ChangePasswordPage';

// Each page is its own download, fetched the first time it is opened.
const DashboardPage = lazy(() => import('./pages/DashboardPage').then((m) => ({ default: m.DashboardPage })));
const ReportsPage = lazy(() => import('./pages/reports/ReportsPage').then((m) => ({ default: m.ReportsPage })));
const FormsPage = lazy(() => import('./pages/FormsPage').then((m) => ({ default: m.FormsPage })));
const FormBuilderPage = lazy(() => import('./pages/FormBuilderPage').then((m) => ({ default: m.FormBuilderPage })));
const RecordsPage = lazy(() => import('./pages/RecordsPage').then((m) => ({ default: m.RecordsPage })));
const ListsPage = lazy(() => import('./pages/ListsPage').then((m) => ({ default: m.ListsPage })));
const UsersPage = lazy(() => import('./pages/admin/UsersPage').then((m) => ({ default: m.UsersPage })));
const RolesPage = lazy(() => import('./pages/admin/RolesPage').then((m) => ({ default: m.RolesPage })));
const SettingsPage = lazy(() => import('./pages/admin/SettingsPage').then((m) => ({ default: m.SettingsPage })));
const OrganizationPage = lazy(() => import('./pages/admin/OrganizationPage').then((m) => ({ default: m.OrganizationPage })));
const OldOrganisationRedirect = lazy(() => import('./pages/admin/OrganizationPage').then((m) => ({ default: m.OldOrganisationRedirect })));
const BarcodeTemplatesPage = lazy(() => import('./pages/admin/BarcodeTemplatesPage').then((m) => ({ default: m.BarcodeTemplatesPage })));
const LabelDesignerPage = lazy(() => import('./pages/admin/LabelDesignerPage').then((m) => ({ default: m.LabelDesignerPage })));
const TaxPage = lazy(() => import('./pages/admin/TaxScreens').then((m) => ({ default: m.TaxPage })));
const LogsPage = lazy(() => import('./pages/admin/LogsPage').then((m) => ({ default: m.LogsPage })));
const TenantsPage = lazy(() => import('./pages/admin/TenantsPage').then((m) => ({ default: m.TenantsPage })));
const TranslationsPage = lazy(() => import('./pages/admin/TranslationsPage').then((m) => ({ default: m.TranslationsPage })));
const LanguagesPage = lazy(() => import('./pages/admin/LanguagesPage').then((m) => ({ default: m.LanguagesPage })));
const CurrenciesPage = lazy(() => import('./pages/admin/CurrenciesPage').then((m) => ({ default: m.CurrenciesPage })));
const MenusPage = lazy(() => import('./pages/admin/MenusPage').then((m) => ({ default: m.MenusPage })));
const ProductsPage = lazy(() => import('./pages/admin/MenusPage').then((m) => ({ default: m.ProductsPage })));
const AssetsPage = lazy(() => import('./pages/asset/AssetsPage').then((m) => ({ default: m.AssetsPage })));
const AssetDetailPage = lazy(() => import('./pages/asset/AssetDetailPage').then((m) => ({ default: m.AssetDetailPage })));
const AssetFormPage = lazy(() => import('./pages/asset/AssetFormPage').then((m) => ({ default: m.AssetFormPage })));
const WorkOrdersPage = lazy(() => import('./pages/maintenance/WorkOrdersPage').then((m) => ({ default: m.WorkOrdersPage })));
const WorkOrderPage = lazy(() => import('./pages/maintenance/WorkOrderPage').then((m) => ({ default: m.WorkOrderPage })));
const PlansPage = lazy(() => import('./pages/maintenance/PlansPage').then((m) => ({ default: m.PlansPage })));
const TicketsPage = lazy(() => import('./pages/tickets/TicketsPage').then((m) => ({ default: m.TicketsPage })));
const TicketPage = lazy(() => import('./pages/tickets/TicketPage').then((m) => ({ default: m.TicketPage })));
const TicketSettingsPage = lazy(() => import('./pages/tickets/TicketSettingsPage').then((m) => ({ default: m.TicketSettingsPage })));
const AuditsPage = lazy(() => import('./pages/audit/AuditsPage').then((m) => ({ default: m.AuditsPage })));
const CampaignPage = lazy(() => import('./pages/audit/CampaignPage').then((m) => ({ default: m.CampaignPage })));
const ScanPage = lazy(() => import('./pages/audit/ScanPage').then((m) => ({ default: m.ScanPage })));

const WO_ANY = ['Maintenance.WorkOrders.Read', 'Maintenance.WorkOrders.Manage', 'Maintenance.WorkOrders.Execute'];
const TICKET_ANY = ['Ticket.Tickets.Read', 'Ticket.Tickets.Work', 'Ticket.Tickets.Raise'];
const AUDIT_ANY = ['Audit.Campaigns.Read', 'Audit.Campaigns.Manage', 'Audit.Campaigns.Conduct', 'Audit.Campaigns.Approve'];

/** Shows the page only when the user has the permission; otherwise a short explanation. */
function Guard({ permission, children }: { permission: string | string[]; children: React.ReactElement }) {
  const { can } = useAuth();
  const t = useT();
  const ok = (Array.isArray(permission) ? permission : [permission]).some(can);
  return ok ? children : <div className="empty">{t('app.noPermission', 'You do not have permission to open this page. Ask your administrator.')}</div>;
}

function Home() {
  const { can, preferences } = useAuth();
  // The user's default screen from the user master, when they may open it.
  const screen = SCREENS.find((s) => s.code === preferences.defaultScreen);
  if (screen && (!screen.permission || can(screen.permission))) return <Navigate to={screen.code} replace />;
  if (can('Reporting.Reports.View')) return <Navigate to="/dashboard" replace />;
  if (can('Asset.Assets.Read')) return <Navigate to="/assets" replace />;
  if (can('Audit.Campaigns.Conduct')) return <Navigate to="/audits" replace />;
  if (can('Ticket.Tickets.Raise')) return <Navigate to="/tickets" replace />;
  if (can('Configuration.Forms.View')) return <Navigate to="/forms" replace />;
  if (can('System.Tenants.Manage')) return <Navigate to="/system/tenants" replace />;
  return <Navigate to="/records" replace />;
}

export function App() {
  const { status, user } = useAuth();
  const t = useT();
  if (status === 'loading') return <div className="center-page">{t('common.loadingDots', 'Loading…')}</div>;
  if (status === 'signedOut') return <LoginPage />;
  if (user?.mustChangePassword) return <ChangePasswordPage />;

  return (
    <BrowserRouter>
      <Routes>
        <Route path="audits/:code/scan" element={<Guard permission={AUDIT_ANY}><Suspense fallback={<div className="center-page">{t('common.loadingDots', 'Loading…')}</div>}><ScanPage /></Suspense></Guard>} />
        <Route element={<Layout />}>
          <Route index element={<Home />} />
          <Route path="forms" element={<FormsPage />} />
          <Route path="forms/:code" element={<FormBuilderPage />} />
          <Route path="lists" element={<ListsPage />} />
          <Route path="lists/:code" element={<ListsPage />} />
          <Route path="records" element={<RecordsPage />} />
          <Route path="records/:code" element={<RecordsPage />} />
          <Route path="assets" element={<Guard permission="Asset.Assets.Read"><AssetsPage /></Guard>} />
          <Route path="assets/setup" element={<Navigate to="/admin/masters/categories" replace />} />
          <Route path="assets/new" element={<Guard permission="Asset.Assets.Manage"><AssetFormPage /></Guard>} />
          <Route path="assets/:tag/edit" element={<Guard permission="Asset.Assets.Manage"><AssetFormPage /></Guard>} />
          <Route path="assets/:tag" element={<Guard permission="Asset.Assets.Read"><AssetDetailPage /></Guard>} />
          <Route path="maintenance/work-orders" element={<Guard permission={WO_ANY}><WorkOrdersPage /></Guard>} />
          <Route path="maintenance/work-orders/:no" element={<Guard permission={WO_ANY}><WorkOrderPage /></Guard>} />
          <Route path="maintenance/plans" element={<Guard permission={WO_ANY}><PlansPage /></Guard>} />
          <Route path="tickets" element={<Guard permission={TICKET_ANY}><TicketsPage /></Guard>} />
          <Route path="tickets/settings/:kind" element={<Guard permission={['Ticket.Settings.Manage', 'Ticket.Tickets.Read']}><TicketSettingsPage /></Guard>} />
          <Route path="tickets/settings" element={<Navigate to="/tickets/settings/sla" replace />} />
          <Route path="tickets/:no" element={<Guard permission={TICKET_ANY}><TicketPage /></Guard>} />
          <Route path="dashboard" element={<Guard permission="Reporting.Reports.View"><DashboardPage /></Guard>} />
          <Route path="reports" element={<Guard permission="Reporting.Reports.View"><ReportsPage /></Guard>} />
          <Route path="audits" element={<Guard permission={AUDIT_ANY}><AuditsPage /></Guard>} />
          <Route path="audits/:code" element={<Guard permission={AUDIT_ANY}><CampaignPage /></Guard>} />
          <Route path="admin/users" element={<Guard permission="Platform.Users.Read"><UsersPage /></Guard>} />
          <Route path="admin/roles" element={<Guard permission="Platform.Roles.Read"><RolesPage /></Guard>} />
          <Route path="admin/masters/:master" element={<Guard permission="Platform.Organization.Read"><OrganizationPage /></Guard>} />
          <Route path="admin/masters" element={<Navigate to="/admin/masters/locations" replace />} />
          <Route path="admin/organisation" element={<OldOrganisationRedirect />} />
          <Route path="admin/tax/:kind" element={<Guard permission="Platform.Organization.Read"><TaxPage /></Guard>} />
          <Route path="admin/templates/barcode" element={<Guard permission="Platform.Organization.Read"><BarcodeTemplatesPage /></Guard>} />
          <Route path="admin/templates/barcode/:code" element={<Guard permission="Platform.Organization.Read"><LabelDesignerPage /></Guard>} />
          <Route path="admin/templates" element={<Navigate to="/admin/templates/barcode" replace />} />
          <Route path="admin/tax" element={<Navigate to="/admin/tax/rates" replace />} />
          <Route path="admin/settings" element={<Guard permission="Platform.Tenant.Manage"><SettingsPage /></Guard>} />
          <Route path="admin/logs" element={<Guard permission={['Platform.Logs.Read', 'Platform.Audit.Read']}><LogsPage /></Guard>} />
          <Route path="system/tenants" element={<Guard permission="System.Tenants.Manage"><TenantsPage /></Guard>} />
          <Route path="system/languages" element={<Guard permission="System.Translations.Manage"><LanguagesPage /></Guard>} />
          <Route path="system/currencies" element={<Guard permission="System.Currencies.Manage"><CurrenciesPage /></Guard>} />
          <Route path="system/translations" element={<Guard permission="System.Translations.Manage"><TranslationsPage scope="global" /></Guard>} />
          <Route path="admin/app-translation" element={<Navigate to="/admin/translations" replace />} />
          <Route path="admin/translations" element={<Guard permission="Platform.Translations.Manage"><TranslationsPage scope="tenant" /></Guard>} />
          <Route path="system/menus" element={<Guard permission="System.Menus.Manage"><MenusPage /></Guard>} />
          <Route path="system/products" element={<Guard permission="System.Menus.Manage"><ProductsPage /></Guard>} />
          <Route path="*" element={<div className="empty">{t('app.notFound', 'This page does not exist.')}</div>} />
        </Route>
      </Routes>
    </BrowserRouter>
  );
}
