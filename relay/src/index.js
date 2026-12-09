// DualScreen relay (Cloudflare Worker + Durable Object).
//
// Lets a phone on mobile data reach its paired PC on another network. Both sides open an outbound
// WebSocket on port 443, so no NAT traversal, firewall rule or TURN is needed:
//
//   wss://<worker>/v1/<room>?role=pc   (the PC, one socket per paired phone, idle until the phone arrives)
//   wss://<worker>/v1/<room>?role=dev  (the phone)
//
// <room> = first 40 hex chars of SHA-256("dualscreen/relay/1|" + hostId + "|" + SHA-256hex(deviceToken)).
// Only the paired PC and phone know the device token, so nobody else can guess the room. The relay only
// forwards bytes: the session inside is TLS between PC and phone (the phone pins the PC certificate), so the
// relay cannot read or alter the video.
//
// Control text messages from the relay: "peer:1" (the other side is connected), "peer:0" (it left).
// "ping" is answered with "pong" by the runtime without waking the object (keeps the free plan cheap).
//
// GET /v1/<room>/presence -> {"pc":true|false}: lets the phone show which paired PCs are on (DualScreen open
// and connected to the relay) even from another network. Reveals nothing to anyone who doesn't know the room.

const ROOM_RE = /^\/v1\/([0-9a-f]{40})(\/presence)?$/;

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    if (url.pathname === "/" || url.pathname === "/health") {
      return new Response("dualscreen-relay ok", { headers: { "content-type": "text/plain" } });
    }
    const m = ROOM_RE.exec(url.pathname);
    if (m && m[2]) return env.ROOMS.get(env.ROOMS.idFromName(m[1])).fetch(request);
    const role = url.searchParams.get("role");
    if (!m || (role !== "pc" && role !== "dev")) return new Response("not found", { status: 404 });
    if (request.headers.get("Upgrade") !== "websocket") return new Response("expected websocket", { status: 426 });
    const id = env.ROOMS.idFromName(m[1]);
    return env.ROOMS.get(id).fetch(request);
  },
};

export class Room {
  constructor(state) {
    this.state = state;
    this.state.setWebSocketAutoResponse(new WebSocketRequestResponsePair("ping", "pong"));
  }

  socketsOf(role) {
    return this.state.getWebSockets(role);
  }

  async fetch(request) {
    const url = new URL(request.url);
    if (url.pathname.endsWith("/presence")) {
      return new Response(JSON.stringify({ pc: this.socketsOf("pc").length > 0 }), {
        headers: { "content-type": "application/json", "cache-control": "no-store" },
      });
    }
    const role = url.searchParams.get("role");
    const other = role === "pc" ? "dev" : "pc";
    // A new connection of the same role replaces the previous one (reconnects, app restarts).
    for (const old of this.socketsOf(role)) {
      try { old.close(4000, "replaced"); } catch {}
    }
    const pair = new WebSocketPair();
    const [client, server] = Object.values(pair);
    this.state.acceptWebSocket(server, [role]);
    const peers = this.socketsOf(other);
    if (peers.length > 0) {
      server.send("peer:1");
      for (const p of peers) { try { p.send("peer:1"); } catch {} }
    }
    return new Response(null, { status: 101, webSocket: client });
  }

  async webSocketMessage(ws, message) {
    const role = this.state.getTags(ws)[0];
    const other = role === "pc" ? "dev" : "pc";
    for (const p of this.socketsOf(other)) {
      try { p.send(message); } catch {}
    }
  }

  async webSocketClose(ws) {
    this.leave(ws);
  }

  async webSocketError(ws) {
    this.leave(ws);
  }

  leave(ws) {
    const role = this.state.getTags(ws)[0];
    const other = role === "pc" ? "dev" : "pc";
    // Only announce if no other socket of that role remains (a replaced socket is not a departure).
    if (this.socketsOf(role).some((s) => s !== ws)) return;
    for (const p of this.socketsOf(other)) { try { p.send("peer:0"); } catch {} }
  }
}
