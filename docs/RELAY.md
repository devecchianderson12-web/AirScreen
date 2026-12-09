# Relé por Internet (Cloudflare Worker)

Permite conectar el teléfono con la PC **desde otra red** (datos móviles, otra Wi‑Fi). PC y teléfono abren una
conexión saliente (puerto 443) a una «sala» privada del relé, así que funciona detrás de cualquier router, NAT de
operadora o firewall, sin abrir puertos, sin administrador y sin TURN.

- Código: [`relay/`](../relay) (`src/index.js`, `wrangler.jsonc`). Un *Durable Object* `Room` por sala.
- Sala = primeros 40 caracteres de `hex(SHA-256("dualscreen/relay/1|" + hostId + "|" + SHA-256hex(tokenDelTeléfono)))`.
  Solo la PC y el teléfono vinculados conocen el token, así que nadie más puede adivinar la sala.
- El relé solo reenvía bytes: dentro va **TLS de extremo a extremo** (el teléfono fija el certificado de la PC).
- Mensajes de control: `peer:1` / `peer:0` (el otro lado entró/salió); `ping` → `pong` sin despertar al objeto.
- `GET /v1/<sala>/presence` → `{"pc":true|false}`: el teléfono muestra qué PC vinculadas están encendidas
  (DualScreen abierto y conectado al relé) aunque esté en otra red. Sin la sala no se puede consultar.
- Por el relé el vídeo se limita a 8 Mbps (12 como máximo) y 60 fps.

## Costo y límites
Plan **Workers Free** de Cloudflare, sin tarjeta: 100.000 pedidos por día. Los mensajes WebSocket que recibe el
relé cuentan 1 pedido cada 20; a 8 Mbps y 60 fps rinde varias horas de uso diario. Si se pasa del límite, el relé
deja de responder hasta el día siguiente: **no cobra nada**.

## Publicarlo (una vez)
1. Cloudflare → **Workers & Pages** → **Create** → **Import a repository** → `AirScreen`.
2. **Project name** `dualscreen-relay` · **Branch** `main` · **Root directory** `relay` · **Build command** vacío ·
   **Deploy command** `npx wrangler deploy` · **API token**: «Create new token». Sin variables ni secretos.
3. Abrir `https://dualscreen-relay.<subdominio>.workers.dev/` → debe decir `dualscreen-relay ok`.
4. La dirección está en `dualscreen.repo.json` (`relayUrl`, Windows) y en `RelayTransport.DEFAULT_URL` (Android).

## Pruebas
CI levanta el relé con `wrangler dev` y prueba una sesión TLS completa a través de él (`RelayTests`).
