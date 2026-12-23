import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { CreatureCustomEffectsPanel } from './CreatureCustomEffectsPanel';
import { apiClient, ApiHttpError } from '../services/apiClient';
import { ToastProvider } from '../context/ToastContext';
import { ConfirmProvider } from '../context/ConfirmContext';
import type { CreatureCustomEffectDto } from '../types/customEffects';

vi.mock('../services/apiClient', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../services/apiClient')>();
  return {
    ...actual,
    apiClient: {
      getCreatureCustomEffects: vi.fn(),
      createCreatureCustomEffect: vi.fn(),
      activateCreatureCustomEffect: vi.fn(),
      endCreatureCustomEffect: vi.fn(),
      deleteCreatureCustomEffect: vi.fn(),
    },
  };
});

const exaltationEffect: CreatureCustomEffectDto = {
  id: 'eff-exalt-1',
  creatureId: 'hero-judope',
  name: 'Dagas Exaltadas',
  kind: 'Exaltation',
  description: 'Aumenta el daño pero suma Exhaustion al terminar.',
  isActive: false,
  exhaustionOnEnd: 1,
  turnTrigger: 'None',
  triggerEffectType: 'None',
  triggerFormula: null,
  createdAt: '2026-12-23T00:00:00Z',
  updatedAt: '2026-12-23T00:00:00Z',
};

function renderWithProviders(ui: React.ReactElement) {
  return render(
    <ToastProvider>
      <ConfirmProvider>{ui}</ConfirmProvider>
    </ToastProvider>
  );
}

describe('CreatureCustomEffectsPanel Component Suite', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('activates Exaltation, then ends it with ConfirmProvider and syncs +1 Exhaustion', async () => {
    const onSync = vi.fn().mockResolvedValue(undefined);
    vi.mocked(apiClient.getCreatureCustomEffects).mockResolvedValue([exaltationEffect]);
    vi.mocked(apiClient.activateCreatureCustomEffect).mockResolvedValue({
      ...exaltationEffect,
      isActive: true,
    });
    vi.mocked(apiClient.endCreatureCustomEffect).mockResolvedValue({
      effect: { ...exaltationEffect, isActive: false },
      exhaustionDeltaAdded: 1,
    });

    renderWithProviders(
      <CreatureCustomEffectsPanel
        creatureId="hero-judope"
        creatureName="Judope"
        onCombatEffectSync={onSync}
      />
    );

    const activateBtn = await screen.findByTestId('activate-effect-btn-eff-exalt-1');
    fireEvent.click(activateBtn);

    await waitFor(() => {
      expect(onSync).toHaveBeenCalledWith(
        expect.objectContaining({ hasActiveExaltation: true, exhaustionDeltaAdded: 0 })
      );
    });

    const endBtn = await screen.findByTestId('end-effect-btn-eff-exalt-1');
    fireEvent.click(endBtn);

    const confirmBtn = await screen.findByRole('button', { name: /Confirmar/i });
    fireEvent.click(confirmBtn);

    await waitFor(() => {
      expect(onSync).toHaveBeenCalledWith(
        expect.objectContaining({ hasActiveExaltation: false, exhaustionDeltaAdded: 1 })
      );
    });
  });

  it('shows inline error with Retry button on load failure and recovers on retry (ADR-0021)', async () => {
    vi.mocked(apiClient.getCreatureCustomEffects)
      .mockRejectedValueOnce(new ApiHttpError('Error temporal', 500))
      .mockResolvedValueOnce([exaltationEffect]);

    renderWithProviders(
      <CreatureCustomEffectsPanel creatureId="hero-judope" creatureName="Judope" />
    );

    await waitFor(() => {
      expect(screen.getByTestId('custom-effects-load-error')).toBeInTheDocument();
    });

    fireEvent.click(document.getElementById('custom-effects-retry-btn')!);

    await waitFor(() => {
      expect(screen.queryByTestId('custom-effects-load-error')).not.toBeInTheDocument();
      expect(screen.getByText(/Dagas Exaltadas/i)).toBeInTheDocument();
    });
  });
});
