import React, { useState } from 'react';
import { describe, it, expect, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { ToastProvider, useToast } from './ToastContext';
import { ConfirmProvider, useConfirm } from './ConfirmContext';
import i18n from '../i18n';

const ToastHarness: React.FC = () => {
  const { showToast } = useToast();
  return (
    <button
      type="button"
      onClick={() =>
        showToast({
          type: 'error',
          title: 'Error de API',
          message: 'No tienes permisos.',
          correlationId: 'corr-xyz-99',
        })
      }
    >
      Trigger Toast
    </button>
  );
};

const ConfirmHarness: React.FC = () => {
  const confirm = useConfirm();
  const [result, setResult] = useState<string>('idle');
  return (
    <div>
      <button
        type="button"
        onClick={async () => {
          const ok = await confirm({
            title: 'Eliminar',
            message: '¿Deseas eliminar este recurso?',
            variant: 'danger',
          });
          setResult(ok ? 'confirmed' : 'cancelled');
        }}
      >
        Ask Confirm
      </button>
      <span data-testid="confirm-result">{result}</span>
    </div>
  );
};

describe('ToastProvider and ConfirmProvider', () => {
  beforeEach(async () => {
    await i18n.changeLanguage('es');
  });

  it('displays toast with message & correlationId and dismisses when closed', () => {
    render(
      <ToastProvider>
        <ToastHarness />
      </ToastProvider>
    );

    fireEvent.click(screen.getByRole('button', { name: 'Trigger Toast' }));
    expect(screen.getByTestId('toast-error')).toBeInTheDocument();
    expect(screen.getByText('No tienes permisos.')).toBeInTheDocument();
    expect(screen.getByText(/corr-xyz-99/)).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Cerrar notificación' }));
    expect(screen.queryByTestId('toast-error')).not.toBeInTheDocument();
  });

  it('resolves ConfirmProvider true on confirm and false on Escape or cancel', async () => {
    render(
      <ConfirmProvider>
        <ConfirmHarness />
      </ConfirmProvider>
    );

    // 1. Confirm
    fireEvent.click(screen.getByRole('button', { name: 'Ask Confirm' }));
    expect(screen.getByTestId('confirm-dialog')).toBeInTheDocument();
    fireEvent.click(document.getElementById('confirm-dialog-confirm-btn')!);

    await waitFor(() => {
      expect(screen.getByTestId('confirm-result').textContent).toBe('confirmed');
    });

    // 2. Cancel via Escape key
    fireEvent.click(screen.getByRole('button', { name: 'Ask Confirm' }));
    expect(screen.getByTestId('confirm-dialog')).toBeInTheDocument();
    fireEvent.keyDown(window, { key: 'Escape' });

    await waitFor(() => {
      expect(screen.getByTestId('confirm-result').textContent).toBe('cancelled');
    });
  });
});
