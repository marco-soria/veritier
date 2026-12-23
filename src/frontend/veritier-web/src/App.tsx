import { Route, Routes } from 'react-router';
import { SignedInRoutes } from './access/SignedInRoutes.tsx';
import { Layout } from './layout/Layout.tsx';
import { AccessPage } from './pages/AccessPage.tsx';
import { CustomerFilePage } from './pages/CustomerFilePage.tsx';
import { CustomerFilesPage } from './pages/CustomerFilesPage.tsx';
import { HomePage } from './pages/HomePage.tsx';
import { NotFoundPage } from './pages/NotFoundPage.tsx';
import { PrivacyPage } from './pages/PrivacyPage.tsx';

export function App() {
  return (
    <Routes>
      <Route element={<Layout />}>
        <Route index element={<HomePage />} />
        <Route element={<SignedInRoutes />}>
          <Route path="customer-files" element={<CustomerFilesPage />} />
          <Route path="customer-files/:id" element={<CustomerFilePage />} />
          <Route path="access" element={<AccessPage />} />
        </Route>
        <Route path="privacy" element={<PrivacyPage />} />
        <Route path="*" element={<NotFoundPage />} />
      </Route>
    </Routes>
  );
}
