import { useMyAccess } from '../access/MyAccess.tsx';
import { PageHeading } from '../layout/PageHeading.tsx';

export function AccessPage() {
  const { roles, isGuest } = useMyAccess();

  return (
    <>
      <PageHeading>Your access</PageHeading>
      {isGuest ? (
        <p>Guest: read-only access</p>
      ) : (
        <>
          <p>{roles.length === 1 ? 'Your role:' : 'Your roles:'}</p>
          <ul className="list-disc pl-6">
            {roles.map((role) => (
              <li key={role}>{role}</li>
            ))}
          </ul>
        </>
      )}
    </>
  );
}
