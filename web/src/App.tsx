import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { App as AntApp, ConfigProvider } from 'antd';
import viVN from 'antd/locale/vi_VN';
import type { ReactNode } from 'react';
import { createBrowserRouter, RouterProvider, type RouteObject } from 'react-router-dom';
import { ApiError } from '@/api/problem';
import { AuthProvider } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { DocumentsPage } from '@/features/doc/DocumentsPage';
import { EmployeesPage } from '@/features/hr/EmployeesPage';
import { RolesPage } from '@/features/iam/RolesPage';
import { UsersPage } from '@/features/iam/UsersPage';
import { BranchesPage } from '@/features/org/BranchesPage';
import { DepartmentsPage } from '@/features/org/DepartmentsPage';
import { PositionsPage } from '@/features/org/PositionsPage';
import { ApprovalInboxPage } from '@/features/sys/ApprovalInboxPage';
import { AppLayout } from '@/layout/AppLayout';
import { NotFound, RequireAuth, RequirePermission } from '@/layout/guards';
import { HomePage } from '@/pages/HomePage';
import { LoginPage } from '@/pages/LoginPage';

export function createQueryClient() {
  return new QueryClient({
    defaultOptions: {
      queries: {
        staleTime: 15_000,
        refetchOnWindowFocus: false,
        // Lỗi 4xx là kết quả nghiệp vụ/quyền – không thử lại.
        retry: (count, error) => !(error instanceof ApiError && error.status < 500) && count < 2,
      },
    },
  });
}

const guard = (anyOf: readonly string[], page: ReactNode) => <RequirePermission anyOf={anyOf}>{page}</RequirePermission>;

export const routes: RouteObject[] = [
  { path: '/login', element: <LoginPage /> },
  {
    path: '/',
    element: (
      <RequireAuth>
        <AppLayout />
      </RequireAuth>
    ),
    children: [
      { index: true, element: <HomePage /> },
      { path: 'approvals', element: guard([P.workflowTask.decide], <ApprovalInboxPage />) },
      { path: 'org/branches', element: guard([P.branch.read], <BranchesPage />) },
      { path: 'org/departments', element: guard([P.department.read], <DepartmentsPage />) },
      { path: 'org/positions', element: guard([P.position.read], <PositionsPage />) },
      { path: 'hr/employees', element: guard([P.employee.read], <EmployeesPage />) },
      { path: 'iam/users', element: guard([P.user.read], <UsersPage />) },
      { path: 'iam/roles', element: guard([P.role.read], <RolesPage />) },
      { path: 'doc/documents', element: guard([P.document.read], <DocumentsPage />) },
      { path: '*', element: <NotFound /> },
    ],
  },
];

export function Providers({ client, children }: { client: QueryClient; children: ReactNode }) {
  return (
    <ConfigProvider locale={viVN} theme={{ token: { colorPrimary: '#1765ad', borderRadius: 6 } }}>
      <AntApp>
        <QueryClientProvider client={client}>
          <AuthProvider>{children}</AuthProvider>
        </QueryClientProvider>
      </AntApp>
    </ConfigProvider>
  );
}

const queryClient = createQueryClient();
const router = createBrowserRouter(routes);

export function App() {
  return (
    <Providers client={queryClient}>
      <RouterProvider router={router} />
    </Providers>
  );
}
