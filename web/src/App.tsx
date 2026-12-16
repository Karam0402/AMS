import { DashboardPage } from './pages/DashboardPage';
import { ReportsPage } from './pages/reports/ReportsPage';
import { BrowserRouter, Navigate, Route, Routes } from 'react-router';
import { useAuth } from './auth/AuthContext';
import { Layout } from './components/Layout';
import { LoginPage } from './pages/LoginPage';
import { ChangePasswordPage } from './pages/ChangePasswordPage';
import { FormsPage } from './pages/FormsPage';
import { FormBuilderPage } from './pages/FormBuilderPage';
import { RecordsPage } from './pages/RecordsPage';
import { ListsPage } from './pages/ListsPage';
import { UsersPage } from './pages/admin/UsersPage';
import { RolesPage } from './pages/admin/RolesPage';
import { SettingsPage } from './pages/admin/SettingsPage';
import { OrganizationPage } from './pages/admin/OrganizationPage';
import { LogsPage } from './pages/admin/LogsPage';
import { TenantsPage } from './pages/admin/TenantsPage';
import { AssetsPage } from './pages/asset/AssetsPage';
import { AssetDetailPage } from './pages/asset/AssetDetailPage';
import { AssetSetupPage } from './pages/asset/AssetSetupPage';
import { WorkOrdersPage } from './pages/maintenance/WorkOrdersPage';
import { WorkOrderPage } from './pages/maintenance/WorkOrderPage';
import { PlansPage } from './pages/maintenance/PlansPage';
import { TicketsPage } from './pages/tickets/TicketsPage';
import { TicketPage } from './pages/tickets/TicketPage';
import { TicketSettingsPage } from './pages/tickets/TicketSettingsPage';
import { AuditsPage } from './pages/audit/AuditsPage';
import { CampaignPage } from './pages/audit/CampaignPage';
import { ScanPage } from './pages/audit/ScanPage';

const WO_ANY = ['Maintenance.WorkOrders.Read', 'Maintenance.WorkOrders.Manage', 'Maintenance.WorkOrders.Execute'];
const TICKET_ANY = ['Ticket.Tickets.Read', 'Ticket.Tickets.Work', 'Ticket.Tickets.Raise'];
const AUDIT_ANY = ['Audit.Campaigns.Read', 'Audit.Campaigns.Manage', 'Audit.Campaigns.Conduct', 'Audit.Campaigns.Approve'];

/** Shows the page only when the user has the permission; otherwise a short explanation. */
function Guard({ permission, children }: { permission: string | string[]; children: React.ReactElement }) {
  const { can } = useAuth();
  const ok = (Array.isArray(permission) ? permission : [permission]).some(can);
  return ok ? children : <div className="empty">You do not have permission to open this page. Ask your administrator.</div>;
}

function Home() {
  const { can } = useAuth();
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
  if (status === 'loading') return <div className="center-page">Loading…</div>;
  if (status === 'signedOut') return <LoginPage />;
  if (user?.mustChangePassword) return <ChangePasswordPage />;

  return (
    <BrowserRouter>
      <Routes>
        <Route path="audits/:code/scan" element={<Guard permission={AUDIT_ANY}><ScanPage /></Guard>} />
        <Route element={<Layout />}>
          <Route index element={<Home />} />
          <Route path="forms" element={<FormsPage />} />
          <Route path="forms/:code" element={<FormBuilderPage />} />
          <Route path="lists" element={<ListsPage />} />
          <Route path="lists/:code" element={<ListsPage />} />
          <Route path="records" element={<RecordsPage />} />
          <Route path="records/:code" element={<RecordsPage />} />
          <Route path="assets" element={<Guard permission="Asset.Assets.Read"><AssetsPage /></Guard>} />
          <Route path="assets/setup" element={<Guard permission="Asset.Assets.Read"><AssetSetupPage /></Guard>} />
          <Route path="assets/:tag" element={<Guard permission="Asset.Assets.Read"><AssetDetailPage /></Guard>} />
          <Route path="maintenance/work-orders" element={<Guard permission={WO_ANY}><WorkOrdersPage /></Guard>} />
          <Route path="maintenance/work-orders/:no" element={<Guard permission={WO_ANY}><WorkOrderPage /></Guard>} />
          <Route path="maintenance/plans" element={<Guard permission={WO_ANY}><PlansPage /></Guard>} />
          <Route path="tickets" element={<Guard permission={TICKET_ANY}><TicketsPage /></Guard>} />
          <Route path="tickets/settings" element={<Guard permission={['Ticket.Settings.Manage', 'Ticket.Tickets.Read']}><TicketSettingsPage /></Guard>} />
          <Route path="tickets/:no" element={<Guard permission={TICKET_ANY}><TicketPage /></Guard>} />
          <Route path="dashboard" element={<Guard permission="Reporting.Reports.View"><DashboardPage /></Guard>} />
          <Route path="reports" element={<Guard permission="Reporting.Reports.View"><ReportsPage /></Guard>} />
          <Route path="audits" element={<Guard permission={AUDIT_ANY}><AuditsPage /></Guard>} />
          <Route path="audits/:code" element={<Guard permission={AUDIT_ANY}><CampaignPage /></Guard>} />
          <Route path="admin/users" element={<Guard permission="Platform.Users.Read"><UsersPage /></Guard>} />
          <Route path="admin/roles" element={<Guard permission="Platform.Roles.Read"><RolesPage /></Guard>} />
          <Route path="admin/organisation" element={<Guard permission="Platform.Organization.Read"><OrganizationPage /></Guard>} />
          <Route path="admin/settings" element={<Guard permission="Platform.Tenant.Manage"><SettingsPage /></Guard>} />
          <Route path="admin/logs" element={<Guard permission={['Platform.Logs.Read', 'Platform.Audit.Read']}><LogsPage /></Guard>} />
          <Route path="system/tenants" element={<Guard permission="System.Tenants.Manage"><TenantsPage /></Guard>} />
          <Route path="*" element={<div className="empty">This page does not exist.</div>} />
        </Route>
      </Routes>
    </BrowserRouter>
  );
}
