import { Route, Routes } from 'react-router';
import { PrepareRoutes } from './access/PrepareRoutes.tsx';
import { SignedInRoutes } from './access/SignedInRoutes.tsx';
import { Layout } from './layout/Layout.tsx';
import { AccessPage } from './pages/AccessPage.tsx';
import { CustomerFilePage } from './pages/CustomerFilePage.tsx';
import { CustomerFilesPage } from './pages/CustomerFilesPage.tsx';
import { EditCustomerFilePage } from './pages/EditCustomerFilePage.tsx';
import { HomePage } from './pages/HomePage.tsx';
import { NewCustomerFilePage } from './pages/NewCustomerFilePage.tsx';
import { NotFoundPage } from './pages/NotFoundPage.tsx';
import { PrivacyPage } from './pages/PrivacyPage.tsx';

export function App() {
  return (
    <Routes>
      <Route element={<Layout />}>
        <Route index element={<HomePage />} />
        <Route element={<SignedInRoutes />}>
          <Route path="customer-files" element={<CustomerFilesPage />} />
          <Route element={<PrepareRoutes />}>
            <Route path="customer-files/new" element={<NewCustomerFilePage />} />
            <Route path="customer-files/:id/edit" element={<EditCustomerFilePage />} />
          </Route>
          <Route path="customer-files/:id" element={<CustomerFilePage />} />
          <Route path="access" element={<AccessPage />} />
        </Route>
        <Route path="privacy" element={<PrivacyPage />} />
        <Route path="*" element={<NotFoundPage />} />
      </Route>
    </Routes>
  );
}
