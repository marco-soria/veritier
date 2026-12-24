import { contactEmail } from '../contact.ts';
import { PageHeading } from '../layout/PageHeading.tsx';

export function PrivacyPage() {
  return (
    <>
      <PageHeading>Privacy notice</PageHeading>
      <h2>Your account</h2>
      <p>
        Microsoft Entra External ID holds the email address you sign up with, to sign you in. VeriTier stores only an
        opaque id for you. It does not store your name or email, and it asks for no other personal data.
      </p>
      <h2>In your browser</h2>
      <p>
        While you are signed in, the Microsoft sign-in library keeps your session in this browser tab. The session can
        include your name and email. It is removed when you sign out or close the tab.
      </p>
      <p>If you choose a light or dark theme, your browser keeps that choice until you clear the data of this site.</p>
      <h2>The data you see</h2>
      <p>All customer data in VeriTier is synthetic. It describes no real person.</p>
      <h2>How long customer data is kept</h2>
      <p>
        VeriTier shows how such a product removes personal data. After a rejection or the end of a relationship, the
        data of the customer is kept for 7 days. A draft that nobody changes is kept for 30 days. Then an admin can
        erase it. A draft can also be erased at once when the customer asks for it. These periods are for this demo and
        are not legal advice: real rules ask to keep the records of a customer for years.
      </p>
      <p>
        An erasure removes the name, the date of birth, the document, the declared data, and every result, case and
        decision about them. What stays is an empty file with its history: what was done, when, and an opaque id of who
        did it. Backups of the database keep a copy for about 8 more days, and then it is gone from there too.
      </p>
      <h2>Deleting your account</h2>
      <p>
        To have your account deleted, write to <a href={`mailto:${contactEmail}`}>{contactEmail}</a> from the address
        you signed up with.
      </p>
    </>
  );
}
