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

/** Shows the page only when the user has the permission; otherwise a short explanation. */
function Guard({ permission, children }: { permission: string | string[]; children: React.ReactElement }) {
  const { can } = useAuth();
  const ok = (Array.isArray(permission) ? permission : [permission]).some(can);
  return ok ? children : <div className="empty">You do not have permission to open this page. Ask your administrator.</div>;
}

function Home() {
  const { can } = useAuth();
  if (can('Asset.Assets.Read')) return <Navigate to="/assets" replace />;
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
