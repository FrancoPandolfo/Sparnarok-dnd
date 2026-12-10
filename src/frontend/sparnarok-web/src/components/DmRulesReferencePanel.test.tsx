import { describe, it, expect } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { DmRulesReferencePanel } from './DmRulesReferencePanel';

describe('DmRulesReferencePanel', () => {
  it('expands and filters D&D 2024 rules by search query', () => {
    render(<DmRulesReferencePanel />);

    fireEvent.click(screen.getByRole('button', { name: /Referencia Rápida/i }));
    const searchInput = screen.getByPlaceholderText(/Buscar regla/i);
    fireEvent.change(searchInput, { target: { value: 'Exhaustion' } });

    expect(screen.getByText(/Agotamiento \(Exhaustion 2024\)/i)).toBeTruthy();
  });
});
