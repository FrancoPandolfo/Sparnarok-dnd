import React, { useState } from 'react';
import { useTranslation } from 'react-i18next';

export type RollMode = 'normal' | 'advantage' | 'disadvantage';

export interface QuickDiceRollerProps {
  onRoll?: (summary: string) => void;
  rollFn?: (sides: number) => number;
}

const DICE_SIDES = [4, 6, 8, 10, 12, 20, 100] as const;

const defaultRoll = (sides: number) => Math.floor(Math.random() * sides) + 1;

export const QuickDiceRoller: React.FC<QuickDiceRollerProps> = ({
  onRoll,
  rollFn = defaultRoll,
}) => {
  const { t } = useTranslation();
  const [modifierInput, setModifierInput] = useState<string>('0');
  const [mode, setMode] = useState<RollMode>('normal');
  const [lastResult, setLastResult] = useState<{
    total: number;
    detail: string;
    isCrit: boolean;
    isFumble: boolean;
  } | null>(null);

  const handleRoll = (sides: number) => {
    const parsedMod = Number.parseInt(modifierInput, 10);
    const modifier = Number.isNaN(parsedMod) ? 0 : Math.min(20, Math.max(-10, parsedMod));
    const isD20Advantage = sides === 20 && mode !== 'normal';
    const r1 = rollFn(sides);
    const r2 = isD20Advantage ? rollFn(sides) : null;

    const chosen =
      r2 === null
        ? r1
        : mode === 'advantage'
        ? Math.max(r1, r2)
        : Math.min(r1, r2);

    const total = chosen + modifier;
    const modStr = modifier === 0 ? '' : modifier > 0 ? ` + ${modifier}` : ` - ${Math.abs(modifier)}`;
    const modeTag =
      r2 === null
        ? ''
        : mode === 'advantage'
        ? ` [${t('liveCombat.diceAdvShort', 'VENT')}: ${r1}, ${r2}]`
        : ` [${t('liveCombat.diceDisShort', 'DESV')}: ${r1}, ${r2}]`;

    const isCrit = sides === 20 && chosen === 20;
    const isFumble = sides === 20 && chosen === 1;
    const detail = `1d${sides}${modStr} = ${total} (${chosen}${modeTag})`;

    setLastResult({ total, detail, isCrit, isFumble });
    onRoll?.(`🎲 ${detail}`);
  };

  return (
    <section
      id="quick-dice-roller"
      data-testid="quick-dice-roller"
      style={{
        marginTop: '0.9rem',
        padding: '0.75rem 1rem',
        borderRadius: '10px',
        background: 'var(--bg-panel)',
        border: '1px solid rgba(255, 255, 255, 0.12)',
        display: 'flex',
        flexDirection: 'column',
        gap: '0.55rem',
      }}
    >
      <div style={{ display: 'flex', flexWrap: 'wrap', alignItems: 'center', gap: '0.45rem' }}>
        <strong style={{ fontSize: '0.82rem', color: '#e2e8f0' }}>
          🎲 {t('liveCombat.quickDiceTitle', 'Dado Rápido')}
        </strong>

        {DICE_SIDES.map((sides) => (
          <button
            key={sides}
            type="button"
            className="btn btn-xs btn-secondary"
            onClick={() => handleRoll(sides)}
            style={{ fontSize: '0.76rem', padding: '0.18rem 0.5rem' }}
          >
            d{sides}
          </button>
        ))}

        <label style={{ display: 'inline-flex', alignItems: 'center', gap: '0.25rem', fontSize: '0.76rem', color: '#cbd5e1' }}>
          {t('liveCombat.diceMod', 'Mod')}:
          <input
            type="number"
            aria-label={t('liveCombat.diceMod', 'Mod')}
            value={modifierInput}
            min={-10}
            max={20}
            onChange={(e) => setModifierInput(e.target.value)}
            onBlur={() => {
              const parsed = Number.parseInt(modifierInput, 10);
              setModifierInput(Number.isNaN(parsed) ? '0' : String(Math.min(20, Math.max(-10, parsed))));
            }}
            style={{
              width: '52px',
              padding: '0.12rem 0.3rem',
              borderRadius: '6px',
              background: 'rgba(30, 41, 59, 0.9)',
              color: 'var(--text-primary)',
              border: '1px solid rgba(255,255,255,0.18)',
              fontSize: '0.76rem',
            }}
          />
        </label>

        <select
          aria-label={t('liveCombat.diceMode', 'Modo d20')}
          value={mode}
          onChange={(e) => setMode(e.target.value as RollMode)}
          style={{
            padding: '0.15rem 0.4rem',
            borderRadius: '6px',
            background: 'rgba(30, 41, 59, 0.9)',
            color: 'var(--text-primary)',
            border: '1px solid rgba(255,255,255,0.18)',
            fontSize: '0.76rem',
          }}
        >
          <option value="normal">{t('liveCombat.diceNormal', 'Normal')}</option>
          <option value="advantage">{t('liveCombat.diceAdvantage', 'Ventaja (2d20↑)')}</option>
          <option value="disadvantage">{t('liveCombat.diceDisadvantage', 'Desventaja (2d20↓)')}</option>
        </select>
      </div>

      {lastResult && (
        <div
          data-testid="quick-dice-result"
          style={{
            fontSize: '0.84rem',
            fontWeight: 600,
            color: lastResult.isCrit ? '#4ade80' : lastResult.isFumble ? '#f87171' : 'var(--text-primary)',
          }}
        >
          {lastResult.isCrit && '🌟 ¡20 NATURAL! '}
          {lastResult.isFumble && '💀 ¡1 NATURAL! '}
          {lastResult.detail}
        </div>
      )}
    </section>
  );
};
