# Guía rápida: Cómo usar la API REST de Sparnarok

Sparnarok expone una **API REST** completa (documentada con **Swagger / OpenAPI**) para consultar y cargar datos de forma directa, rápida y programática: bestiario (incluyendo carga masiva con *upsert*), armas, armaduras, maestrías D&D 2024, notas privadas de sesión, Partys, encuentros, Party Stash y simulaciones de combate de Montecarlo.

- **Base URL:** `https://sparnarok-dnd.onrender.com`
- **Documentación interactiva (Swagger UI):** `https://sparnarok-dnd.onrender.com/swagger`
- **Contrato OpenAPI JSON:** `https://sparnarok-dnd.onrender.com/swagger/v1/swagger.json`

---

## Paso 1: Obtener tu API Token (`spk_live_...`)

*(Tu cuenta debe estar habilitada en la whitelist por el administrador.)*

1. Ingresá a **https://sparnarokdnd.onrender.com** e iniciá sesión.
2. Hacé clic en **👤 Mi Perfil** en la barra superior.
3. Abrí la pestaña **🔌 Integración MCP (API Tokens)**.
4. Elegí un nombre (ej. `Script Bestiario`), la expiración y marcá únicamente los **scopes (permisos)** que necesites.
5. Tocá **+ Generar Token MCP** y copiá el secreto (`spk_live_...`) inmediatamente — **solo se muestra una vez**.

> **Nota:** Ese mismo token funciona tanto para la **API REST** como para el **Servidor MCP**.

---

## Paso 2: Probar desde Swagger UI (sin código)

1. Abrí **https://sparnarok-dnd.onrender.com/swagger**.
2. Hacé clic en el botón **Authorize** (arriba a la derecha).
3. Pegá tu token `spk_live_...` en el campo `Value` y confirmá *(Swagger agrega el prefijo `Bearer ` automáticamente y recuerda la autorización al recargar)*.
4. Abrí cualquier endpoint, tocá **Try it out** y luego **Execute**.

---

## Paso 3: Permisos (Scopes) por Endpoint

Cada llamada con PAT (`Authorization: Bearer spk_live_...`) valida automáticamente el scope requerido:

| Scope | Endpoints habilitados |
| :--- | :--- |
| *(cualquier PAT válido)* | `GET /api/auth/me`, `GET /api/users/profile`, `GET /api/v1/codexstatus`, `GET /health` |
| `codex:read` | `GET /api/v1/creatures`, `GET /api/v1/creatures/{id}`, `GET /api/v1/weaponmasteries`, `GET /api/v1/dpr-baselines`, `GET /api/v1/reference/equipment`, `GET /api/ingestion/weapons`, `GET /api/ingestion/armors` |
| `bestiary:write` | `POST /api/v1/creatures`, `POST /api/v1/creatures/bulk` (*upsert*), `POST /api/v1/creatures/custom`, `PUT/DELETE /api/v1/creatures/{id}`, `POST/DELETE /api/v1/creatures/{id}/actions`, `POST /api/v1/creatures/{id}/equip`, `POST /api/v1/creatures/{id}/masteries/{masteryId}` |
| `catalog:admin` *(solo Admin)* | `POST /api/ingestion/weapons` (CSV), `POST /api/ingestion/armors` (CSV), `POST /api/ingestion/open5e/monsters/sync` |
| `notes:read` | `GET /api/v1/parties/{partyId}/notes`, `GET /api/v1/parties/{partyId}/notes/{id}` *(solo tus propias notas)* |
| `notes:write` | `POST / PUT / DELETE /api/v1/parties/{partyId}/notes` *(solo tus propias notas)* |
| `parties:read` | `GET /api/v1/parties`, `GET /api/v1/parties/{id}`, `GET /api/v1/parties/{id}/stash`, `GET /api/v1/parties/{id}/funds`, `GET /api/v1/parties/{id}/crafting`, `GET /api/v1/encounters` |
| `parties:write` | `POST/PUT/DELETE /api/v1/parties`, `POST/DELETE /api/v1/parties/{id}/stash`, `PUT /api/v1/parties/{id}/funds` *(solo DM)*, `POST/PUT/DELETE /api/v1/encounters` |
| `simulation:run` | `POST /api/simulation/montecarlo` |

*(Los endpoints de gestión de credenciales y tokens `/api/v1/tokens`, `/api/auth/set-password`, `/api/auth/link-google` y `PUT /api/users/profile` están bloqueados para PATs por seguridad y solo funcionan desde la sesión web.)*

---

## Paso 4: Ejemplos prácticos con `curl`

Reemplazá `TU_TOKEN` por tu `spk_live_...`.

### 1. Listar criaturas del Bestiario (paginado)
```bash
curl -s "https://sparnarok-dnd.onrender.com/api/v1/creatures?page=1&pageSize=20" \
  -H "Authorization: Bearer TU_TOKEN"
```
*(La cabecera `X-Total-Count` devuelve el total de criaturas disponibles.)*

### 2. Importación masiva con *Upsert* (hasta 200 criaturas por request)
Si ya existe una criatura tuya con el mismo nombre (sin distinguir mayúsculas), se **actualiza** en lugar de duplicarse:
```bash
curl -X POST "https://sparnarok-dnd.onrender.com/api/v1/creatures/bulk" \
  -H "Authorization: Bearer TU_TOKEN" \
  -H "Content-Type: application/json" \
  -d '{
    "creatures": [
      {
        "name": "Goblin Explorador",
        "size": "Small",
        "type": "Humanoid",
        "alignment": "Neutral Evil",
        "challengeRating": 0.25,
        "speedFeet": 30,
        "strength": 8,
        "dexterity": 14,
        "constitution": 10,
        "intelligence": 10,
        "wisdom": 8,
        "charisma": 8,
        "maxHitPoints": 12,
        "armorClassBase": 13,
        "shieldBonus": 0,
        "allowsDexterityModifier": true
      }
    ]
  }'
```
Respuesta ejemplo: `{ "processed": 1, "inserted": 1, "updated": 0, "failed": 0, "errors": [], "creatures": [...] }`.

### 3. Crear una nota privada de sesión
```bash
curl -X POST "https://sparnarok-dnd.onrender.com/api/v1/parties/PARTY_ID/notes" \
  -H "Authorization: Bearer TU_TOKEN" \
  -H "Content-Type: application/json" \
  -d '{
    "title": "Sesión 12 - La Cripta",
    "content": "Derrotamos al nigromante y recuperamos el sello."
  }'
```

### 4. Ejecutar una simulación de Montecarlo
```bash
curl -X POST "https://sparnarok-dnd.onrender.com/api/simulation/montecarlo" \
  -H "Authorization: Bearer TU_TOKEN" \
  -H "Content-Type: application/json" \
  -d '{
    "teamA": [{ "creatureId": "GUID_HEROE" }],
    "teamB": [{ "creatureId": "GUID_MONSTRUO" }],
    "iterations": 1000,
    "targetingStrategy": "LowestHp"
  }'
```

---

## Límites, Deduplicación y Errores

- **Rate Limiting:**
  - General por PAT en `/api/*`: **120 solicitudes / minuto**.
  - Importación masiva (`POST /api/v1/creatures/bulk`): **10 lotes / minuto** (máximo 200 criaturas y 2 MB por lote).
  - Al superarlo devuelve `429 Too Many Requests` con header `Retry-After`.
- **Duplicados:**
  - `POST /api/v1/creatures/bulk` hace **upsert** por nombre (no duplica).
  - Altas individuales (`POST /api/v1/creatures`, `POST /api/v1/creatures/custom`, `POST /api/v1/creatures/{id}/actions`) devuelven `409 Conflict` si ya existe el mismo nombre.
- **Formato de errores (RFC 7807):** todos los errores devuelven `application/problem+json` con `status`, `title`, `detail`, `errorCode` y `correlationId` (y responden en español o inglés según el header `Accept-Language: es` / `en`).

### Diario de Campaña Compartido (DM + Jugadores)
| Endpoint | Scope PAT | Descripción |
| :--- | :--- | :--- |
| `GET /api/v1/parties/{partyId}/journal` | `notes:read` | Lista entradas paginadas (`category`, `status`, `search`, `page`, `pageSize`). Los Jugadores solo ven entradas reveladas o propias. |
| `POST /api/v1/parties/{partyId}/journal` | `notes:write` | Crea o actualiza (`upsertByTitle: true`) una entrada (`Quest`, `Npc`, `Location`, `Faction`, `Handout`, `Lore`). Jugadores solo si el DM habilitó contribuciones para esa categoría. |
| `PUT /api/v1/parties/{partyId}/journal/{entryId}` | `notes:write` | Edita una entrada (DM cualquiera; Jugador solo propias). |
| `PATCH /api/v1/parties/{partyId}/journal/{entryId}/visibility` | `notes:write` | Solo DM: revela u oculta una entrada a los jugadores (al revelar emite `ReceiveJournalReveal` por SignalR). |
| `DELETE /api/v1/parties/{partyId}/journal/{entryId}` | `notes:write` | Elimina una entrada (DM cualquiera; Jugador solo propias). |
| `PATCH /api/v1/parties/{partyId}/journal-settings` | `parties:write` | Solo DM: activa/desactiva `allowPlayerJournalContributions` y define categorías permitidas. |

### Efectos Custom de Campaña (Exaltaciones, Lingering Injuries y Turn Triggers)
| Endpoint | Scope PAT | Descripción |
| :--- | :--- | :--- |
| `GET /api/v1/creatures/{creatureId}/custom-effects` | `codex:read` | Lista Exaltaciones, Lingering Injuries y efectos de inicio/fin de turno de la criatura. |
| `GET /api/v1/parties/{partyId}/custom-effects` | `parties:read` | Consulta batch (sin N+1) de todos los efectos custom de los miembros de la Party. |
| `POST /api/v1/creatures/{creatureId}/custom-effects` | `bestiary:write` | Crea un efecto custom (máx. 30 por criatura, fórmulas acotadas `<= 20d100`). |
| `POST /api/v1/creatures/{creatureId}/custom-effects/{effectId}/activate` | `bestiary:write` | Activa un efecto custom (ej. Exaltación). |
| `POST /api/v1/creatures/{creatureId}/custom-effects/{effectId}/end` | `bestiary:write` | Finaliza un efecto custom y devuelve `exhaustionDeltaAdded`. |
| `DELETE /api/v1/creatures/{creatureId}/custom-effects/{effectId}` | `bestiary:write` | Elimina permanentemente un efecto custom. |
