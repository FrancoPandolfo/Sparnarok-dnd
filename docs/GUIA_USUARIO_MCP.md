# Guía rápida: Cómo conectar y usar el MCP de Sparnarok

Sparnarok cuenta con un servidor **MCP (Model Context Protocol)** que te permite conectar tu asistente de IA (Antigravity, Cursor, VS Code, Claude Desktop, Gemini CLI, etc.) para consultar y cargar datos directamente en la app: bestias del bestiario, armas, armaduras, tus notas privadas de sesión, el Party Stash, encuentros y simulaciones de combate.

---

## Paso 1: Generar tu Token MCP personal

1. Ingresá a **https://sparnarok-dnd.onrender.com** e iniciá sesión con tu cuenta.
2. En la barra superior, hacé clic en **👤 Mi Perfil**.
3. Abrí la pestaña **🔌 Integración MCP (API Tokens)**.
4. Completá los datos del token:
   - **Nombre:** algo descriptivo (ej. `Mi PC`, `Cursor`, `Claude Desktop`).
   - **Expiración:** el plazo que prefieras.
   - **Permisos (Scopes):** marcá solo los que necesites:
     - `codex:read` — Consultar bestiario, armas, armaduras y maestrías D&D 2024.
     - `bestiary:write` — Crear criaturas propias, agregar acciones, equiparlas y crear héroes custom.
     - `notes:read` / `notes:write` — Leer, crear, editar, anexar y borrar **tus propias notas privadas** de sesión.
     - `parties:read` / `parties:write` — Ver tus Partys/encuentros/Stash, agregar loot y actualizar fondos (fondos solo DM).
     - `simulation:run` — Ejecutar simulaciones de combate de Montecarlo.
     - `catalog:admin` *(solo si tu cuenta es Admin)* — Carga masiva de bestias globales, armas, armaduras y sincronización con Open5e.
5. Hacé clic en **+ Generar Token MCP**.
6. **Copiá el token (`spk_live_...`) en ese momento:** por seguridad, solo se muestra una única vez.

> **Seguridad:** El token es personal y actúa con tu cuenta. No lo compartas con nadie. Si necesitás desactivarlo, podés revocarlo en cualquier momento desde **Mi Perfil → Integración MCP**.

---

## Paso 2: Conectar el MCP en tu asistente de IA

En la misma pestaña **Integración MCP** de Sparnarok vas a ver el JSON ya armado con tu token. Elegí la opción según el cliente que uses:

### Opción A — Antigravity, Cursor, VS Code (Streamable HTTP)
Agregá esto en la configuración de servidores MCP de tu cliente:

```json
{
  "mcpServers": {
    "sparnarok": {
      "url": "https://sparnarok-dnd.onrender.com/mcp",
      "headers": {
        "Authorization": "Bearer spk_live_TU_TOKEN_AQUI"
      }
    }
  }
}
```

### Opción B — Claude Desktop, Gemini CLI u otros clientes `stdio`
*(Requiere tener Node.js / `npx` instalado)*

```json
{
  "mcpServers": {
    "sparnarok": {
      "command": "npx",
      "args": [
        "-y",
        "mcp-remote",
        "https://sparnarok-dnd.onrender.com/mcp",
        "--header",
        "Authorization: Bearer spk_live_TU_TOKEN_AQUI"
      ]
    }
  }
}
```

Guardá la configuración y reiniciá (o recargá) tu cliente de IA.

---

## Paso 3: Cómo usarlo (ejemplos prácticos)

Una vez conectado, podés pedirle cosas en lenguaje natural a tu asistente y va a usar las herramientas de Sparnarok automáticamente:

- **Consultar tu perfil y Partys:**
  - *"Mostrame mis Partys en Sparnarok."*
- **Gestionar tus notas privadas de sesión:**
  - *"Creá una nota de sesión en mi Party 'La Fortaleza' con el resumen de hoy: ..."*
  - *"Agregá al final de mi última nota que conseguimos la llave de obsidiana."*
  - *"Buscá en mis notas todo lo que anoté sobre el nigromante."*
- **Cargar criaturas al Bestiario:**
  - *"Creá esta criatura en mi bestiario de Sparnarok a partir de este bloque de estadísticas: [pegar texto]."*
  - *"Agregale el ataque 'Garra Sombría' a la criatura que acabo de crear."*
- **Party Stash y Encuentros:**
  - *"Mostrame qué hay en el Party Stash de mi campaña."*
  - *"Agregá 2 Pociones de Curación al Stash de la Party."*
  - *"Armá un encuentro balanceado para mi Party usando monstruos del bestiario."*
- **Simulaciones de combate:**
  - *"Corré una simulación de Montecarlo entre mi héroe y un Owlbear para ver las probabilidades."*

---

## Notas útiles
- **Privacidad:** Tus notas privadas solo las podés ver vos (ni otros jugadores ni el DM tienen acceso desde el MCP).
- **Límite de uso:** Cada token permite hasta **60 solicitudes por minuto**. Si lo superás, esperá unos segundos y volvé a intentar.

### Herramientas MCP del Diario de Campaña
- `list_campaign_journal` (`notes:read`): lista Misiones, NPCs, Lugares, Facciones, Handouts y Lore de una Party (respetando visibilidad DM vs Jugador).
- `upsert_campaign_journal_entry` (`notes:write`): crea o actualiza por título y categoría sin duplicados (ideal para cargar lore o resúmenes de sesión con IA).
- `set_journal_entry_visibility` (`notes:write`): exclusivo DM — revela u oculta una entrada y notifica en vivo a la Party.
