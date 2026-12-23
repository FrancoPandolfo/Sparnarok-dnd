import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { AuthModal } from './AuthModal';

const mockLoginConventional = vi.fn();
const mockRegisterConventional = vi.fn();
const mockLoginWithGoogle = vi.fn();

vi.mock('../context/AuthContext', () => ({
  useAuth: () => ({
    loginConventional: mockLoginConventional,
    registerConventional: mockRegisterConventional,
    loginWithGoogle: mockLoginWithGoogle,
  }),
}));

vi.mock('@react-oauth/google', () => ({
  GoogleLogin: () => <div data-testid="google-login-mock">GoogleLogin</div>,
}));

describe('AuthModal Component Suite', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('does not render when closed', () => {
    const { container } = render(<AuthModal isOpen={false} onClose={vi.fn()} />);
    expect(container.firstChild).toBeNull();
  });

  it('submits conventional login and closes modal on success', async () => {
    mockLoginConventional.mockResolvedValueOnce(undefined);
    const onClose = vi.fn();

    render(<AuthModal isOpen={true} onClose={onClose} />);

    fireEvent.change(screen.getByLabelText(/Correo Electrónico/i), {
      target: { value: 'hero@sparnarok.dnd' },
    });
    fireEvent.change(screen.getByLabelText(/Contraseña/i), {
      target: { value: 'Secret123!' },
    });

    const form = screen.getByRole('dialog').querySelector('form')!;
    fireEvent.submit(form);

    await waitFor(() => {
      expect(mockLoginConventional).toHaveBeenCalledWith('hero@sparnarok.dnd', 'Secret123!');
      expect(onClose).toHaveBeenCalledTimes(1);
    });
  });

  it('validates minimum password length on register tab and shows alert', async () => {
    render(<AuthModal isOpen={true} onClose={vi.fn()} initialTab="register" />);

    fireEvent.change(screen.getByLabelText(/Nombre o Alias/i), {
      target: { value: 'Judope' },
    });
    fireEvent.change(screen.getByLabelText(/Correo Electrónico/i), {
      target: { value: 'judope@sparnarok.dnd' },
    });
    fireEvent.change(screen.getByLabelText(/Contraseña/i), {
      target: { value: '123' },
    });

    const form = screen.getByRole('dialog').querySelector('form')!;
    fireEvent.submit(form);

    expect(await screen.findByRole('alert')).toHaveTextContent(/6 caracteres/i);
    expect(mockRegisterConventional).not.toHaveBeenCalled();
  });

  it('surfaces localized error banner when login fails', async () => {
    mockLoginConventional.mockRejectedValueOnce(new Error('Credenciales inválidas'));

    render(<AuthModal isOpen={true} onClose={vi.fn()} />);

    fireEvent.change(screen.getByLabelText(/Correo Electrónico/i), {
      target: { value: 'wrong@sparnarok.dnd' },
    });
    fireEvent.change(screen.getByLabelText(/Contraseña/i), {
      target: { value: 'WrongPass1!' },
    });

    const form = screen.getByRole('dialog').querySelector('form')!;
    fireEvent.submit(form);

    expect(await screen.findByRole('alert')).toHaveTextContent(/Credenciales inválidas/i);
  });
});
