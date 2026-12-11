import React from 'react';
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { AppErrorBoundary } from './AppErrorBoundary';
import i18n from '../i18n';

const Bomb: React.FC<{ shouldThrow: boolean }> = ({ shouldThrow }) => {
  if (shouldThrow) {
    throw new Error('Simulated render crash');
  }
  return <div data-testid="safe-content">Recovered Content</div>;
};

describe('AppErrorBoundary', () => {
  beforeEach(async () => {
    await i18n.changeLanguage('es');
  });

  it('catches render errors, shows localized fallback, and recovers on Retry click', () => {
    const consoleSpy = vi.spyOn(console, 'error').mockImplementation(() => {});
    const onReset = vi.fn();

    let explode = true;
    const DynamicBomb = () => <Bomb shouldThrow={explode} />;

    const { rerender } = render(
      <AppErrorBoundary sectionName="Bestiary" onReset={onReset}>
        <DynamicBomb />
      </AppErrorBoundary>
    );

    expect(screen.getByTestId('error-boundary-fallback')).toBeInTheDocument();
    expect(screen.getByText(/Simulated render crash/)).toBeInTheDocument();

    explode = false;
    fireEvent.click(screen.getByRole('button', { name: /Reintentar/i }));

    rerender(
      <AppErrorBoundary sectionName="Bestiary" onReset={onReset}>
        <DynamicBomb />
      </AppErrorBoundary>
    );

    expect(onReset).toHaveBeenCalledTimes(1);
    expect(screen.getByTestId('safe-content')).toBeInTheDocument();
    consoleSpy.mockRestore();
  });
});
