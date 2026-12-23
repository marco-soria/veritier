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
      <h2>Deleting your account</h2>
      <p>
        To have your account deleted, write to <a href={`mailto:${contactEmail}`}>{contactEmail}</a> from the address
        you signed up with.
      </p>
    </>
  );
}
