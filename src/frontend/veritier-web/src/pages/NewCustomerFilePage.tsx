import { createCustomerFile } from '../api/customerFiles.ts';
import { CustomerFileForm } from '../customerFiles/CustomerFileForm.tsx';
import { PageHeading } from '../layout/PageHeading.tsx';

export function NewCustomerFilePage() {
  return (
    <>
      <PageHeading>New customer file</PageHeading>
      <CustomerFileForm save={createCustomerFile} cancelTo="/customer-files" />
    </>
  );
}
