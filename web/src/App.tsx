import { BrowserRouter, Navigate, Route, Routes } from 'react-router';
import { useAuth } from './auth/AuthContext';
import { Layout } from './components/Layout';
import { LoginPage } from './pages/LoginPage';
import { FormsPage } from './pages/FormsPage';
import { FormBuilderPage } from './pages/FormBuilderPage';
import { RecordsPage } from './pages/RecordsPage';
import { ListsPage } from './pages/ListsPage';

export function App() {
  const { status } = useAuth();
  if (status === 'loading') return <div className="center-page">Loading…</div>;
  if (status === 'signedOut') return <LoginPage />;

  return (
    <BrowserRouter>
      <Routes>
        <Route element={<Layout />}>
          <Route index element={<Navigate to="/forms" replace />} />
          <Route path="forms" element={<FormsPage />} />
          <Route path="forms/:code" element={<FormBuilderPage />} />
          <Route path="lists" element={<ListsPage />} />
          <Route path="lists/:code" element={<ListsPage />} />
          <Route path="records" element={<RecordsPage />} />
          <Route path="records/:code" element={<RecordsPage />} />
          <Route path="*" element={<div className="empty">This page does not exist.</div>} />
        </Route>
      </Routes>
    </BrowserRouter>
  );
}
