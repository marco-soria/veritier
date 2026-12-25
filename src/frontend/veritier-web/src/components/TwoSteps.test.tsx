import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useState } from 'react';
import { describe, expect, it, vi } from 'vitest';
import { TwoSteps } from './TwoSteps.tsx';

function Example({ onConfirm, isDanger = false }: { onConfirm: () => void; isDanger?: boolean }) {
  const [isConfirming, setIsConfirming] = useState(false);
  return (
    <TwoSteps
      start="Erase"
      question="Erase it?"
      confirm="Yes, erase it"
      isDanger={isDanger}
      busy=""
      isConfirming={isConfirming}
      isBusy={false}
      onConfirming={setIsConfirming}
      onConfirm={onConfirm}
    >
      <p>Nothing brings it back.</p>
    </TwoSteps>
  );
}

describe('the second step', () => {
  it.each([true, false])('reaches "Cancel" before the final button (danger: %s)', async (isDanger) => {
    const onConfirm = vi.fn();
    render(<Example onConfirm={onConfirm} isDanger={isDanger} />);
    await userEvent.tab();
    await userEvent.keyboard('{Enter}');

    // Enter again does nothing: the question has the focus, not a button.
    const question = screen.getByRole('group', { name: 'Erase it?' });
    expect(question).toHaveFocus();
    await userEvent.keyboard('{Enter}');
    expect(onConfirm).not.toHaveBeenCalled();
    expect(
      within(question)
        .getAllByRole('button')
        .map((button) => button.textContent),
    ).toEqual(['Cancel', 'Yes, erase it']);

    await userEvent.tab();
    expect(screen.getByRole('button', { name: 'Cancel' })).toHaveFocus();
    await userEvent.tab();
    expect(screen.getByRole('button', { name: 'Yes, erase it' })).toHaveFocus();
    await userEvent.keyboard('{Enter}');
    expect(onConfirm).toHaveBeenCalledTimes(1);
  });
});
