import { useAuthSession } from '../auth/AuthSession.ts';
import { Button } from '../components/ui/Button.tsx';

export function SignIn() {
  const { signIn, signInFailed } = useAuthSession();

  return (
    <>
      {signInFailed && <p role="alert">Sign-in did not finish. Try again.</p>}
      <Button onClick={() => void signIn()}>Sign in</Button>
    </>
  );
}
