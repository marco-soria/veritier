import { Route, Routes } from 'react-router';
import { PrepareRoutes } from './access/PrepareRoutes.tsx';
import { SignedInRoutes } from './access/SignedInRoutes.tsx';
import { Layout } from './layout/Layout.tsx';
import { AccessPage } from './pages/AccessPage.tsx';
import { AuditPage } from './pages/AuditPage.tsx';
import { CasePage } from './pages/CasePage.tsx';
import { CasesPage } from './pages/CasesPage.tsx';
import { CustomerFilePage } from './pages/CustomerFilePage.tsx';
import { CustomerFilesPage } from './pages/CustomerFilesPage.tsx';
import { DecisionsPage } from './pages/DecisionsPage.tsx';
import { EditCustomerFilePage } from './pages/EditCustomerFilePage.tsx';
import { HomePage } from './pages/HomePage.tsx';
import { NewCustomerFilePage } from './pages/NewCustomerFilePage.tsx';
import { NotFoundPage } from './pages/NotFoundPage.tsx';
import { PrivacyPage } from './pages/PrivacyPage.tsx';
import { RetentionPage } from './pages/RetentionPage.tsx';
import { ReviewsPage } from './pages/ReviewsPage.tsx';
import { RiskPolicyPage } from './pages/RiskPolicyPage.tsx';
import { ScreeningListPage } from './pages/ScreeningListPage.tsx';
import { ScreeningListsPage } from './pages/ScreeningListsPage.tsx';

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
          <Route path="cases" element={<CasesPage />} />
          <Route path="cases/:id" element={<CasePage />} />
          <Route path="decisions" element={<DecisionsPage />} />
          <Route path="reviews" element={<ReviewsPage />} />
          <Route path="screening-lists" element={<ScreeningListsPage />} />
          <Route path="screening-lists/:id" element={<ScreeningListPage />} />
          <Route path="risk-policy" element={<RiskPolicyPage />} />
          <Route path="retention" element={<RetentionPage />} />
          <Route path="audit" element={<AuditPage />} />
          <Route path="access" element={<AccessPage />} />
        </Route>
        <Route path="privacy" element={<PrivacyPage />} />
        <Route path="*" element={<NotFoundPage />} />
      </Route>
    </Routes>
  );
}
