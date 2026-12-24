import { lazy, Suspense, useEffect } from 'react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom';
import { Spin } from 'antd';
import { useTranslation } from 'react-i18next';
import { LanguageProvider } from './i18n/LanguageContext';
import { ThemeProvider } from './app/ThemeProvider';
import { AuthProvider } from './auth/AuthContext';
import { RequireAuth, RequireRoot } from './auth/guards';
import { AppLayout } from './app/AppLayout';
import { LoginPage } from './pages/LoginPage';
import { SelectTablespacePage } from './pages/SelectTablespacePage';
import { NotFoundPage } from './pages/NotFoundPage';

const ExpensesPage = lazy(() =>
  import('./pages/ExpensesPage').then((module) => ({ default: module.ExpensesPage })),
);
const ProfitsPage = lazy(() =>
  import('./pages/ProfitsPage').then((module) => ({ default: module.ProfitsPage })),
);
const LedgerPage = lazy(() =>
  import('./pages/LedgerPage').then((module) => ({ default: module.LedgerPage })),
);
const ReportsPage = lazy(() =>
  import('./pages/ReportsPage').then((module) => ({ default: module.ReportsPage })),
);
const BalancesPage = lazy(() =>
  import('./pages/BalancesPage').then((module) => ({ default: module.BalancesPage })),
);
const OlapPage = lazy(() =>
  import('./pages/OlapPage').then((module) => ({ default: module.OlapPage })),
);
const AdminLayout = lazy(() =>
  import('./pages/admin/AdminLayout').then((module) => ({ default: module.AdminLayout })),
);
const AdminUsersPage = lazy(() =>
  import('./pages/admin/AdminUsersPage').then((module) => ({ default: module.AdminUsersPage })),
);
const AdminGroupsPage = lazy(() =>
  import('./pages/admin/AdminGroupsPage').then((module) => ({ default: module.AdminGroupsPage })),
);
const AdminTablespacesPage = lazy(() =>
  import('./pages/admin/AdminTablespacesPage').then((module) => ({
    default: module.AdminTablespacesPage,
  })),
);
const AdminAclPage = lazy(() =>
  import('./pages/admin/AdminAclPage').then((module) => ({ default: module.AdminAclPage })),
);

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      retry: false,
      refetchOnWindowFocus: false,
    },
  },
});

function AppRoutes() {
  const { t, i18n } = useTranslation();
  useEffect(() => {
    document.title = t('app.title');
  }, [t, i18n.language]);

  return (
    <Suspense
      fallback={
        <div className="hb-center">
          <Spin size="large" />
        </div>
      }
    >
      <Routes>
        <Route path="/login" element={<LoginPage />} />
        <Route path="/select-tablespace" element={<SelectTablespacePage />} />
        <Route element={<RequireAuth />}>
          <Route element={<AppLayout />}>
            <Route index element={<Navigate to="/expenses" replace />} />
            <Route path="expenses" element={<ExpensesPage />} />
            <Route path="profits" element={<ProfitsPage />} />
            <Route path="currency" element={<LedgerPage key="currency" kind="currency" />} />
            <Route path="deposits" element={<LedgerPage key="deposits" kind="deposits" />} />
            <Route path="liabilities" element={<LedgerPage key="liabilities" kind="liabilities" />} />
            <Route path="reports" element={<ReportsPage />} />
            <Route path="balances" element={<BalancesPage />} />
            <Route path="admin" element={<RequireRoot />}>
              <Route element={<AdminLayout />}>
                <Route index element={<Navigate to="users" replace />} />
                <Route path="users" element={<AdminUsersPage />} />
                <Route path="groups" element={<AdminGroupsPage />} />
                <Route path="tablespaces" element={<AdminTablespacesPage />} />
                <Route path="acl" element={<AdminAclPage />} />
              </Route>
            </Route>
            <Route path="olap" element={<OlapPage />} />
            <Route path="*" element={<NotFoundPage />} />
          </Route>
        </Route>
      </Routes>
    </Suspense>
  );
}

export default function App() {
  return (
    <QueryClientProvider client={queryClient}>
      <LanguageProvider>
        <ThemeProvider>
          <BrowserRouter>
            <AuthProvider>
              <AppRoutes />
            </AuthProvider>
          </BrowserRouter>
        </ThemeProvider>
      </LanguageProvider>
    </QueryClientProvider>
  );
}
