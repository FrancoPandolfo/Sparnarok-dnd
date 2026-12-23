# ADR-0023: Full Stat Block Import, Deterministic MCP Combat Builder, Campaign Custom Effects & Natural Turn Parser

- **Estado:** Aceptado
- **Fecha:** 2026-12-23
- **Contexto:** Feedback de campaña en producción para D&D 5e (2024) sobre importación completa de monstruos, armado de combates vía IA/MCP, mecánicas homebrew de campaña (Exaltaciones, Lingering Injuries, efectos *Start/End of Turn*) y agilidad durante el combate en vivo.

## Decisiones Arquitectónicas

### 1. Persistencia de Stat Blocks Completos (`ActionType` + Defensas + OCR)
- Se extendió `ActionType` con `Special = 6` y `LairAction = 7`.
- Se removió `[NotMapped]` de `Creature.AttacksPerTurn` y se persistieron `DamageResistancesCsv`, `DamageVulnerabilitiesCsv` y `DamageImmunitiesCsv` junto con la expansión de `Action.Description` a `8,000` caracteres (migración `PersistCreatureDefensesAndExpandActionDescription`) y `ValueGeneratedNever()` en `Action.Id` para garantizar upserts masivos idempotentes sin errores de concurrencia.
- El importador frontend (`bestiaryImport.ts`) y `CreaturesController` (`POST /api/v1/creatures/bulk`) conservan todas las acciones (tope anti-DoS de 40 por criatura) y defensas, y `CreatureDetailModal` agrupa las secciones al estilo Monster Manual (con bloque `<details>` colapsable para referencias OCR).

### 2. Armado y Lanzamiento de Combates por Nombres Naturales en MCP (`build_and_launch_combat` + `clone_creature_actions`)
- Se introdujo `CreatureNameResolver`, un resolvedor determinista $O(N)$ con normalización NFD, traducción de tokens ES→EN independiente del orden, clave fonética y Damerau-Levenshtein acotado (tolera entradas como `"Dragon adulto blanco"`, `"araacokras"` y `"dragon joven negro"`).
- `build_and_launch_combat` (`parties:write`, exclusivo DM) crea el `Encounter`, instancia enemigos numerados, inicializa `ILiveCombatManager`, persiste el snapshot en la `Party` y difunde proyecciones asimétricas vía `LiveCombatHub`.
- `clone_creature_actions` (`bestiary:write`) aplica verificación anti-IDOR estricta tanto sobre la criatura origen como destino.

### 3. Mecánicas Custom de Campaña (`CreatureCustomEffect`)
- Se creó la tabla `CreatureCustomEffects` (migración `AddCreatureCustomEffects`) con índices compuestos `(CreatureId, IsActive)` y `(CreatureId, TurnTrigger)` y límite de 30 efectos por criatura.
- Soporta `Exaltation` (con `ExhaustionOnEnd` 0..6 aplicado al finalizar), `LingeringInjury`, `CustomStatus` e `ItemEffect` con disparadores `StartOfTurn` / `EndOfTurn` y fórmulas de dados acotadas (`<= 20d100`, `±100` anti-DoS).
- Expuesto vía REST (`/api/v1/creatures/{id}/custom-effects` + batch `/api/v1/parties/{id}/custom-effects`), MCP (`list_creature_custom_effects`, `upsert_creature_custom_effect`, `toggle_creature_custom_effect`) y UI en `LiveCharacterSheetPanel` / `LiveCombatTracker`.

### 4. Parser Determinista Local "Cargar Turno" y Warnings D&D 2024
- Se optó por un parser determinista $O(n)$ en el cliente (`naturalTurnParser.ts`, cero ReDoS, cero latencia de red) con vista previa editable antes de mutar el estado en `LiveCombatHub`.
- Se extendió el formato compacto de condiciones con `EXH:1..6` (`-2×N` a pruebas d20 y `-5×N` ft velocidad) y `EXALTED`, integrando banners y confirmaciones `ConfirmProvider` ante condiciones bloqueantes (`Stunned`, `Paralyzed`, `Incapacitated`, `Unconscious`, `Petrified`).

## Consecuencias
- **Positivas:** Cero pérdida de datos al importar monstruos JSON completos; armado de combates en 1 mensaje desde ChatGPT/Claude; soporte nativo para mecánicas custom de campaña; menor fricción en mesa con "Cargar Turno" y alertas automáticas de `STUNNEADO`.
- **Seguridad y Resiliencia:** Cumplimiento total de ADR-0021 (RFC 7807, validadores localizados, `AppErrorBoundary`, errores inline con Reintentar, anti-IDOR y scopes fail-closed en PAT/MCP).
