/* JustFrame-DeskTray 云端同步 API 与静态 PWA 入口 */
const NOTE_TABS = ["学业", "RM", "其他"];
const MAX_FILE_BYTES = 2 * 1024 * 1024;
const CHUNK_BYTES = 450 * 1024;
const TOMBSTONE_DAYS = 30;

const CORS_HEADERS = {
  "Access-Control-Allow-Origin": "*",
  "Access-Control-Allow-Methods": "GET, POST, PUT, DELETE, OPTIONS",
  "Access-Control-Allow-Headers": "Authorization, Content-Type",
  "Access-Control-Max-Age": "86400"
};

function jsonResponse(payload, status) {
  return new Response(JSON.stringify(payload), {
    status: status || 200,
    headers: Object.assign({ "Content-Type": "application/json; charset=utf-8", "Cache-Control": "no-store" }, CORS_HEADERS)
  });
}

function normalizeIso(value) {
  if (!value) {
    return new Date().toISOString();
  }
  const ms = Date.parse(value);
  if (Number.isNaN(ms)) {
    return new Date().toISOString();
  }
  return new Date(ms).toISOString();
}

function timingSafeEqualStr(a, b) {
  const enc = new TextEncoder();
  const ba = enc.encode(a || "");
  const bb = enc.encode(b || "");
  if (ba.length !== bb.length || ba.length === 0) {
    return false;
  }
  let diff = 0;
  for (let i = 0; i < ba.length; i++) {
    diff |= ba[i] ^ bb[i];
  }
  return diff === 0;
}

function isAuthorized(request, env) {
  const expected = env.SYNC_TOKEN || "";
  if (!expected) {
    return false;
  }
  const header = request.headers.get("Authorization") || "";
  if (!header.startsWith("Bearer ")) {
    return false;
  }
  return timingSafeEqualStr(header.slice(7).trim(), expected);
}

function isSafeFileName(name) {
  if (!name || name.length > 180) {
    return false;
  }
  if (name.includes("/") || name.includes("\\") || name.includes("..") || name.includes("\0")) {
    return false;
  }
  if (name === "." || name.trim() !== name) {
    return false;
  }
  return true;
}

function guessMimeType(name) {
  const dot = name.lastIndexOf(".");
  const ext = dot >= 0 ? name.slice(dot).toLowerCase() : "";
  const map = {
    ".png": "image/png",
    ".jpg": "image/jpeg",
    ".jpeg": "image/jpeg",
    ".gif": "image/gif",
    ".webp": "image/webp",
    ".bmp": "image/bmp",
    ".svg": "image/svg+xml",
    ".tif": "image/tiff",
    ".tiff": "image/tiff",
    ".txt": "text/plain; charset=utf-8",
    ".md": "text/markdown; charset=utf-8",
    ".json": "application/json; charset=utf-8",
    ".csv": "text/csv; charset=utf-8",
    ".pdf": "application/pdf",
    ".doc": "application/msword",
    ".docx": "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
    ".xls": "application/vnd.ms-excel",
    ".xlsx": "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
    ".ppt": "application/vnd.ms-powerpoint",
    ".pptx": "application/vnd.openxmlformats-officedocument.presentationml.presentation",
    ".zip": "application/zip"
  };
  return map[ext] || "application/octet-stream";
}

function bytesToBase64(bytes) {
  let binary = "";
  const step = 0x8000;
  for (let i = 0; i < bytes.length; i += step) {
    const sub = bytes.subarray(i, Math.min(i + step, bytes.length));
    binary += String.fromCharCode.apply(null, sub);
  }
  return btoa(binary);
}

function base64ToBytes(b64) {
  const binary = atob(b64);
  const out = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) {
    out[i] = binary.charCodeAt(i);
  }
  return out;
}

async function sha256Hex(buffer) {
  const digest = await crypto.subtle.digest("SHA-256", buffer);
  const bytes = new Uint8Array(digest);
  let hex = "";
  for (let i = 0; i < bytes.length; i++) {
    hex += bytes[i].toString(16).padStart(2, "0");
  }
  return hex;
}

function mapTodoRow(row) {
  return {
    Id: row.id,
    Text: row.text,
    Done: Boolean(row.done),
    Pinned: Boolean(row.pinned),
    DueDate: row.due_date || null,
    CreatedAt: row.created_at,
    UpdatedAt: row.updated_at,
    Deleted: Boolean(row.deleted)
  };
}

function mapNoteRow(row) {
  return {
    Tab: row.tab,
    Content: row.content || "",
    UpdatedAt: row.updated_at
  };
}

function mapInboxRow(row) {
  return {
    Name: row.name,
    MimeType: row.mime_type,
    Size: row.size,
    Sha256: row.sha256,
    UpdatedAt: row.updated_at,
    Deleted: Boolean(row.deleted)
  };
}

async function pruneOldTombstones(env) {
  const cutoff = new Date(Date.now() - TOMBSTONE_DAYS * 86400 * 1000).toISOString();
  await env.DB.batch([
    env.DB.prepare("DELETE FROM todos WHERE deleted = 1 AND updated_at < ?").bind(cutoff),
    env.DB.prepare("DELETE FROM inbox_files WHERE deleted = 1 AND updated_at < ?").bind(cutoff)
  ]);
}

async function loadFullState(env) {
  const results = await env.DB.batch([
    env.DB.prepare("SELECT id, text, done, pinned, due_date, created_at, updated_at, deleted FROM todos"),
    env.DB.prepare("SELECT tab, content, updated_at FROM notes"),
    env.DB.prepare("SELECT name, mime_type, size, sha256, updated_at, deleted FROM inbox_files ORDER BY updated_at DESC")
  ]);
  const noteMap = new Map();
  for (const row of results[1].results || []) {
    noteMap.set(row.tab, mapNoteRow(row));
  }
  const notes = NOTE_TABS.map(function (tab) {
    return noteMap.get(tab) || { Tab: tab, Content: "", UpdatedAt: "" };
  });
  return {
    ServerTime: new Date().toISOString(),
    Todos: (results[0].results || []).map(mapTodoRow),
    Notes: notes,
    Inbox: (results[2].results || []).map(mapInboxRow)
  };
}

function buildTodoUpsertStmt(db, todo) {
  if (!todo || !todo.Id) {
    return null;
  }
  const id = String(todo.Id).trim();
  if (!id || id.length > 80) {
    return null;
  }
  const text = typeof todo.Text === "string" ? todo.Text : "";
  const done = todo.Done ? 1 : 0;
  const pinned = todo.Pinned ? 1 : 0;
  const dueDate = todo.DueDate ? String(todo.DueDate) : null;
  const createdAt = normalizeIso(todo.CreatedAt);
  const updatedAt = normalizeIso(todo.UpdatedAt || todo.CreatedAt);
  const deleted = todo.Deleted ? 1 : 0;
  return db.prepare(
    "INSERT INTO todos (id, text, done, pinned, due_date, created_at, updated_at, deleted) " +
    "VALUES (?, ?, ?, ?, ?, ?, ?, ?) " +
    "ON CONFLICT(id) DO UPDATE SET " +
    "text = excluded.text, done = excluded.done, pinned = excluded.pinned, " +
    "due_date = excluded.due_date, updated_at = excluded.updated_at, deleted = excluded.deleted " +
    "WHERE excluded.updated_at > todos.updated_at"
  ).bind(id, text, done, pinned, dueDate, createdAt, updatedAt, deleted);
}

function buildNoteUpsertStmt(db, note) {
  if (!note || !NOTE_TABS.includes(note.Tab)) {
    return null;
  }
  if (!note.UpdatedAt) {
    return null;
  }
  const content = typeof note.Content === "string" ? note.Content : "";
  const updatedAt = normalizeIso(note.UpdatedAt);
  return db.prepare(
    "INSERT INTO notes (tab, content, updated_at) VALUES (?, ?, ?) " +
    "ON CONFLICT(tab) DO UPDATE SET content = excluded.content, updated_at = excluded.updated_at " +
    "WHERE excluded.updated_at > notes.updated_at"
  ).bind(note.Tab, content, updatedAt);
}

async function handleApi(request, env, url) {
  if (request.method === "OPTIONS") {
    return new Response(null, { status: 204, headers: CORS_HEADERS });
  }

  if (url.pathname === "/api/health" && request.method === "GET") {
    return jsonResponse({ Ok: true, Service: "justframe-desktray" });
  }

  if (!isAuthorized(request, env)) {
    return jsonResponse({ Ok: false, Error: "Unauthorized" }, 401);
  }

  if (url.pathname === "/api/state" && request.method === "GET") {
    return jsonResponse(await loadFullState(env));
  }

  if (url.pathname === "/api/sync" && request.method === "POST") {
    const body = await request.json();
    const stmts = [];
    if (Array.isArray(body.Todos)) {
      for (const todo of body.Todos) {
        const stmt = buildTodoUpsertStmt(env.DB, todo);
        if (stmt) {
          stmts.push(stmt);
        }
      }
    }
    if (Array.isArray(body.Notes)) {
      for (const note of body.Notes) {
        const stmt = buildNoteUpsertStmt(env.DB, note);
        if (stmt) {
          stmts.push(stmt);
        }
      }
    }
    if (stmts.length > 0) {
      await env.DB.batch(stmts);
    }
    await pruneOldTombstones(env);
    return jsonResponse(await loadFullState(env));
  }

  if (url.pathname === "/api/todo" && request.method === "POST") {
    const todo = await request.json();
    const stmt = buildTodoUpsertStmt(env.DB, todo);
    if (!stmt) {
      return jsonResponse({ Ok: false, Error: "Invalid todo payload" }, 400);
    }
    await stmt.run();
    const row = await env.DB.prepare(
      "SELECT id, text, done, pinned, due_date, created_at, updated_at, deleted FROM todos WHERE id = ?"
    ).bind(String(todo.Id).trim()).first();
    return jsonResponse({ Ok: true, Todo: row ? mapTodoRow(row) : null });
  }

  if (url.pathname === "/api/note" && request.method === "PUT") {
    const note = await request.json();
    const stmt = buildNoteUpsertStmt(env.DB, note);
    if (!stmt) {
      return jsonResponse({ Ok: false, Error: "Invalid note payload" }, 400);
    }
    await stmt.run();
    const row = await env.DB.prepare(
      "SELECT tab, content, updated_at FROM notes WHERE tab = ?"
    ).bind(note.Tab).first();
    return jsonResponse({ Ok: true, Note: row ? mapNoteRow(row) : null });
  }

  if (url.pathname === "/api/inbox/file" && request.method === "PUT") {
    const name = url.searchParams.get("name") || "";
    if (!isSafeFileName(name)) {
      return jsonResponse({ Ok: false, Error: "Invalid file name" }, 400);
    }
    const buf = await request.arrayBuffer();
    if (buf.byteLength === 0 || buf.byteLength > MAX_FILE_BYTES) {
      return jsonResponse({ Ok: false, Error: "File size must be between 1 B and 2 MB" }, 413);
    }
    const bytes = new Uint8Array(buf);
    const updatedAt = normalizeIso(url.searchParams.get("updatedAt"));
    const existing = await env.DB.prepare(
      "SELECT updated_at, sha256, deleted FROM inbox_files WHERE name = ?"
    ).bind(name).first();
    const sha256 = await sha256Hex(buf);
    if (existing && existing.updated_at > updatedAt) {
      const row = await env.DB.prepare(
        "SELECT name, mime_type, size, sha256, updated_at, deleted FROM inbox_files WHERE name = ?"
      ).bind(name).first();
      return jsonResponse({ Ok: true, Skipped: true, File: mapInboxRow(row) });
    }
    const mimeType = request.headers.get("Content-Type") || guessMimeType(name);
    const chunkCount = Math.ceil(bytes.length / CHUNK_BYTES);
    const stmts = [
      env.DB.prepare("DELETE FROM inbox_chunks WHERE name = ?").bind(name)
    ];
    for (let i = 0; i < chunkCount; i++) {
      const slice = bytes.subarray(i * CHUNK_BYTES, Math.min((i + 1) * CHUNK_BYTES, bytes.length));
      stmts.push(
        env.DB.prepare("INSERT INTO inbox_chunks (name, chunk_index, data_base64) VALUES (?, ?, ?)")
          .bind(name, i, bytesToBase64(slice))
      );
    }
    stmts.push(
      env.DB.prepare(
        "INSERT INTO inbox_files (name, mime_type, size, sha256, chunk_count, updated_at, deleted) " +
        "VALUES (?, ?, ?, ?, ?, ?, 0) " +
        "ON CONFLICT(name) DO UPDATE SET " +
        "mime_type = excluded.mime_type, size = excluded.size, sha256 = excluded.sha256, " +
        "chunk_count = excluded.chunk_count, updated_at = excluded.updated_at, deleted = 0"
      ).bind(name, mimeType, bytes.length, sha256, chunkCount, updatedAt)
    );
    await env.DB.batch(stmts);
    return jsonResponse({
      Ok: true,
      File: { Name: name, MimeType: mimeType, Size: bytes.length, Sha256: sha256, UpdatedAt: updatedAt, Deleted: false }
    });
  }

  if (url.pathname === "/api/inbox/file" && request.method === "GET") {
    const name = url.searchParams.get("name") || "";
    if (!isSafeFileName(name)) {
      return jsonResponse({ Ok: false, Error: "Invalid file name" }, 400);
    }
    const meta = await env.DB.prepare(
      "SELECT name, mime_type, size, sha256, chunk_count, updated_at, deleted FROM inbox_files WHERE name = ?"
    ).bind(name).first();
    if (!meta || meta.deleted) {
      return jsonResponse({ Ok: false, Error: "File not found" }, 404);
    }
    const chunksRes = await env.DB.prepare(
      "SELECT chunk_index, data_base64 FROM inbox_chunks WHERE name = ? ORDER BY chunk_index ASC"
    ).bind(name).all();
    const parts = (chunksRes.results || []).map(function (c) { return base64ToBytes(c.data_base64); });
    const total = parts.reduce(function (acc, p) { return acc + p.length; }, 0);
    const merged = new Uint8Array(total);
    let offset = 0;
    for (const part of parts) {
      merged.set(part, offset);
      offset += part.length;
    }
    return new Response(merged, {
      status: 200,
      headers: Object.assign({
        "Content-Type": meta.mime_type || guessMimeType(name),
        "ETag": '"' + meta.sha256 + '"',
        "X-Updated-At": meta.updated_at,
        "Cache-Control": "private, max-age=60"
      }, CORS_HEADERS)
    });
  }

  if (url.pathname === "/api/inbox/file" && request.method === "DELETE") {
    const name = url.searchParams.get("name") || "";
    if (!isSafeFileName(name)) {
      return jsonResponse({ Ok: false, Error: "Invalid file name" }, 400);
    }
    const updatedAt = normalizeIso(url.searchParams.get("updatedAt"));
    const existing = await env.DB.prepare(
      "SELECT updated_at FROM inbox_files WHERE name = ?"
    ).bind(name).first();
    if (existing && existing.updated_at > updatedAt) {
      return jsonResponse({ Ok: true, Skipped: true });
    }
    await env.DB.batch([
      env.DB.prepare("DELETE FROM inbox_chunks WHERE name = ?").bind(name),
      env.DB.prepare(
        "INSERT INTO inbox_files (name, mime_type, size, sha256, chunk_count, updated_at, deleted) " +
        "VALUES (?, 'application/octet-stream', 0, '', 0, ?, 1) " +
        "ON CONFLICT(name) DO UPDATE SET size = 0, sha256 = '', chunk_count = 0, updated_at = excluded.updated_at, deleted = 1"
      ).bind(name, updatedAt)
    ]);
    return jsonResponse({ Ok: true });
  }

  return jsonResponse({ Ok: false, Error: "Not found" }, 404);
}

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    if (url.pathname.startsWith("/api/")) {
      try {
        return await handleApi(request, env, url);
      } catch (err) {
        return jsonResponse({ Ok: false, Error: err && err.message ? err.message : "Internal error" }, 500);
      }
    }
    return env.ASSETS.fetch(request);
  }
};
