import type { PartyFundDto, StashItemDto } from '../types/stash';

export function formatPartyStashJson(
  partyName: string,
  items: readonly StashItemDto[],
  funds: PartyFundDto | null,
  totalWeight: number
): string {
  return JSON.stringify(
    {
      partyName,
      exportedAt: new Date().toISOString(),
      totalWeightLb: Number(totalWeight.toFixed(2)),
      funds: funds
        ? {
            platinum: funds.platinumPieces,
            gold: funds.goldPieces,
            electrum: funds.electrumPieces,
            silver: funds.silverPieces,
            copper: funds.copperPieces,
          }
        : null,
      items: items.map((item) => ({
        name: item.name,
        quantity: item.quantity,
        weightLb: item.weight,
        itemType: item.itemType,
        rarity: item.rarity,
        description: item.description,
      })),
    },
    null,
    2
  );
}

export function formatPartyStashMarkdown(
  partyName: string,
  items: readonly StashItemDto[],
  funds: PartyFundDto | null,
  totalWeight: number
): string {
  const lines: string[] = [
    `# Inventario de Party — ${partyName}`,
    '',
    `**Peso total:** ${totalWeight.toFixed(1)} lb`,
    '',
  ];

  if (funds) {
    lines.push(
      '## Fondos de la Party',
      '',
      `| PP | GP | EP | SP | CP |`,
      `|---:|---:|---:|---:|---:|`,
      `| ${funds.platinumPieces} | ${funds.goldPieces} | ${funds.electrumPieces} | ${funds.silverPieces} | ${funds.copperPieces} |`,
      ''
    );
  }

  lines.push('## Ítems', '');

  if (items.length === 0) {
    lines.push('_Sin ítems registrados._', '');
  } else {
    lines.push(
      '| Ítem | Cant. | Peso (lb) | Tipo | Rareza |',
      '|---|---:|---:|---|---|',
      ...items.map(
        (i) =>
          `| ${i.name} | ${i.quantity} | ${(i.weight * i.quantity).toFixed(1)} | ${i.itemType || '-'} | ${i.rarity || '-'} |`
      ),
      ''
    );
  }

  return lines.join('\n');
}

export function downloadStashFile(filename: string, content: string, mimeType: string): void {
  const blob = new Blob([content], { type: mimeType });
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = filename;
  a.click();
  URL.revokeObjectURL(url);
}
