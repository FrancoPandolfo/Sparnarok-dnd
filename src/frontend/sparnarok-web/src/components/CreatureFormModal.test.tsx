import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, fireEvent, waitFor } from '@testing-library/react';
import { CreatureFormModal } from './CreatureFormModal';
import i18n from '../i18n';

describe('CreatureFormModal Component', () => {
  beforeEach(async () => {
    await i18n.changeLanguage('es');
  });

  it('accepts fractional D&D 5e CR values such as 0.125 and 0.25', async () => {
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    const onClose = vi.fn();

    render(
      <CreatureFormModal isOpen={true} onClose={onClose} onSubmit={onSubmit} />
    );

    const crInput = document.getElementById('creature-cr') as HTMLInputElement;
    expect(crInput.getAttribute('step')).toBe('any');

    const nameInput = document.getElementById('creature-name') as HTMLInputElement;
    fireEvent.change(nameInput, { target: { value: 'Kobold Scout' } });
    fireEvent.change(crInput, { target: { value: '0.125' } });
    expect(crInput.checkValidity()).toBe(true);

    fireEvent.click(document.getElementById('submit-creature-btn')!);

    await waitFor(() => {
      expect(onSubmit).toHaveBeenCalledWith(
        expect.objectContaining({
          name: 'Kobold Scout',
          challengeRating: 0.125,
        })
      );
    });
  });

  it('resets dirty form fields when Cancel button is clicked', () => {
    const onClose = vi.fn();
    const { rerender } = render(
      <CreatureFormModal isOpen={true} onClose={onClose} onSubmit={vi.fn()} />
    );

    const nameInput = document.getElementById('creature-name') as HTMLInputElement;
    fireEvent.change(nameInput, { target: { value: 'Dirty Name' } });
    expect(nameInput.value).toBe('Dirty Name');

    const cancelBtn = document.querySelector('.btn-cancel') as HTMLButtonElement;
    fireEvent.click(cancelBtn);
    expect(onClose).toHaveBeenCalledTimes(1);

    rerender(<CreatureFormModal isOpen={false} onClose={onClose} onSubmit={vi.fn()} />);
    rerender(<CreatureFormModal isOpen={true} onClose={onClose} onSubmit={vi.fn()} />);

    const reopenedNameInput = document.getElementById('creature-name') as HTMLInputElement;
    expect(reopenedNameInput.value).toBe('');
  });
});
