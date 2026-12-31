/* JustFrame 移动端 PWA：液态玻璃待办、思路与轻量文件同步 */
(() => {
  const NOTE_TABS = ["学业", "RM", "其他"];
  const IMAGE_EXTS = [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".tif", ".tiff"];
  const WEEKDAYS = ["周日", "周一", "周二", "周三", "周四", "周五", "周六"];
  const MAX_FILE_BYTES = 2 * 1024 * 1024;
  const COMPRESS_THRESHOLD = 1.6 * 1024 * 1024;

  const LS_URL = "jf_api_url";
  const LS_TOKEN = "jf_sync_token";
  const LS_CACHE = "jf_state_cache";
  const LS_TAB = "jf_note_tab";

  const state = {
    apiUrl: localStorage.getItem(LS_URL) || "https://api.justframe.dev",
    token: localStorage.getItem(LS_TOKEN) || "",
    activeTab: NOTE_TABS.includes(localStorage.getItem(LS_TAB)) ? localStorage.getItem(LS_TAB) : "学业",
    pendingDueDate: null,
    dateModalTargetId: null,
    todos: [],
    notes: NOTE_TABS.map((t) => ({ Tab: t, Content: "", UpdatedAt: "" })),
    inbox: [],
    noteDirty: false,
    noteTimer: null,
    thumbUrls: new Map(),
    deferredInstall: null
  };

  const el = (id) => document.getElementById(id);

  function showToast(msg) {
    const t = el("toast");
    t.textContent = msg;
    t.classList.remove("hidden");
    clearTimeout(showToast._timer);
    showToast._timer = setTimeout(() => t.classList.add("hidden"), 2400);
  }

  function setSyncDot(mode) {
    const dot = el("syncDot");
    dot.className = "status-dot" + (mode ? " " + mode : "");
  }

  function saveCache() {
    localStorage.setItem(LS_CACHE, JSON.stringify({
      Todos: state.todos,
      Notes: state.notes,
      Inbox: state.inbox
    }));
  }

  function loadCache() {
    const raw = localStorage.getItem(LS_CACHE);
    if (!raw) return;
    try {
      const parsed = JSON.parse(raw);
      if (Array.isArray(parsed.Todos)) state.todos = parsed.Todos;
      if (Array.isArray(parsed.Notes)) state.notes = parsed.Notes;
      if (Array.isArray(parsed.Inbox)) state.inbox = parsed.Inbox;
    } catch {
    }
  }

  function authHeaders(extra) {
    return Object.assign({ Authorization: "Bearer " + state.token }, extra || {});
  }

  async function apiFetch(path, options) {
    const opts = Object.assign({}, options || {});
    opts.headers = authHeaders(opts.headers);
    const url = state.apiUrl.replace(/\/+$/, "") + path;
    const res = await fetch(url, opts);
    if (res.status === 401) {
      openTokenModal("口令无效，请重新输入");
      throw new Error("Unauthorized");
    }
    return res;
  }

  function parseIsoMs(s) {
    const ms = Date.parse(s || "");
    return Number.isNaN(ms) ? 0 : ms;
  }

  function formatDateYmd(d) {
    const y = d.getFullYear();
    const m = String(d.getMonth() + 1).padStart(2, "0");
    const day = String(d.getDate()).padStart(2, "0");
    return `${y}-${m}-${day}`;
  }

  function parseInlineDate(raw) {
    const mDays = raw.match(/\s+@(\d{1,4})[dD]$/);
    if (mDays) {
      const days = parseInt(mDays[1], 10);
      const clean = raw.slice(0, mDays.index).trim();
      if (clean && days >= 0 && days <= 3650) {
        const d = new Date();
        d.setHours(0, 0, 0, 0);
        d.setDate(d.getDate() + days);
        return { text: clean, dueDate: formatDateYmd(d) };
      }
    }
    const mFull = raw.match(/\s+@(\d{4})-(\d{1,2})-(\d{1,2})$/);
    if (mFull) {
      const clean = raw.slice(0, mFull.index).trim();
      const d = new Date(parseInt(mFull[1], 10), parseInt(mFull[2], 10) - 1, parseInt(mFull[3], 10));
      if (clean && !Number.isNaN(d.getTime())) {
        return { text: clean, dueDate: formatDateYmd(d) };
      }
    }
    const mShort = raw.match(/\s+@(\d{1,2})[./-](\d{1,2})$/);
    if (mShort) {
      const clean = raw.slice(0, mShort.index).trim();
      const today = new Date();
      today.setHours(0, 0, 0, 0);
      let d = new Date(today.getFullYear(), parseInt(mShort[1], 10) - 1, parseInt(mShort[2], 10));
      if (d < today) d = new Date(today.getFullYear() + 1, parseInt(mShort[1], 10) - 1, parseInt(mShort[2], 10));
      if (clean && !Number.isNaN(d.getTime())) {
        return { text: clean, dueDate: formatDateYmd(d) };
      }
    }
    return { text: raw, dueDate: null };
  }

  function formatDueBadge(dueStr) {
    const parts = (dueStr || "").split("-");
    if (parts.length !== 3) return null;
    const due = new Date(parseInt(parts[0], 10), parseInt(parts[1], 10) - 1, parseInt(parts[2], 10));
    if (Number.isNaN(due.getTime())) return null;
    const today = new Date();
    today.setHours(0, 0, 0, 0);
    const diff = Math.round((due - today) / 86400000);
    const md = `${due.getMonth() + 1}.${due.getDate()}`;
    if (diff > 1) return { text: `${md} 剩${diff}天`, cls: "normal", ts: due.getTime() };
    if (diff === 1) return { text: `${md} 剩1天`, cls: "soon", ts: due.getTime() };
    if (diff === 0) return { text: `${md} 今天`, cls: "soon", ts: due.getTime() };
    return { text: `${md} 超期${-diff}天`, cls: "overdue", ts: due.getTime() };
  }

  function formatSize(bytes) {
    if (bytes < 1024) return `${bytes} B`;
    if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
    return `${(bytes / (1024 * 1024)).toFixed(2)} MB`;
  }

  function isImageName(name) {
    const dot = name.lastIndexOf(".");
    const ext = dot >= 0 ? name.slice(dot).toLowerCase() : "";
    return IMAGE_EXTS.includes(ext);
  }

  function updateClock() {
    const now = new Date();
    const hh = String(now.getHours()).padStart(2, "0");
    const mm = String(now.getMinutes()).padStart(2, "0");
    el("clockText").textContent = `${now.getMonth() + 1}.${now.getDate()} ${WEEKDAYS[now.getDay()]} ${hh}:${mm}`;
  }

  function applyRemoteState(data) {
    if (Array.isArray(data.Todos)) state.todos = data.Todos;
    if (Array.isArray(data.Notes)) {
      const editor = el("notesEditor");
      const activeFocused = document.activeElement === editor && state.noteDirty;
      state.notes = NOTE_TABS.map((tab) => {
        const remote = data.Notes.find((n) => n.Tab === tab);
        const local = state.notes.find((n) => n.Tab === tab);
        if (tab === state.activeTab && activeFocused && local) {
          return local;
        }
        return remote || { Tab: tab, Content: "", UpdatedAt: "" };
      });
    }
    if (Array.isArray(data.Inbox)) state.inbox = data.Inbox;
    saveCache();
    renderTodos();
    renderActiveNoteIfIdle();
    renderInbox();
  }

  async function pullState(silent) {
    if (!state.token) {
      openTokenModal("");
      return;
    }
    setSyncDot("syncing");
    try {
      const res = await apiFetch("/api/state");
      if (!res.ok) throw new Error("HTTP " + res.status);
      const data = await res.json();
      applyRemoteState(data);
      setSyncDot("");
      if (!silent) showToast("已同步");
    } catch {
      setSyncDot("offline");
      if (!silent) showToast("离线或同步失败");
    }
  }

  function genId() {
    const arr = new Uint8Array(16);
    crypto.getRandomValues(arr);
    return Array.from(arr, (b) => b.toString(16).padStart(2, "0")).join("");
  }

  async function pushTodo(todo) {
    saveCache();
    renderTodos();
    if (!state.token) return;
    setSyncDot("syncing");
    try {
      const res = await apiFetch("/api/todo", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(todo)
      });
      if (!res.ok) throw new Error("HTTP " + res.status);
      setSyncDot("");
    } catch {
      setSyncDot("offline");
      showToast("待办已暂存，联网后请点同步");
    }
  }

  function renderTodos() {
    const visible = state.todos.filter((t) => !t.Deleted);
    const ddl = [];
    const anytime = [];
    for (const t of visible) {
      const badge = formatDueBadge(t.DueDate);
      if (badge) ddl.push({ item: t, badge });
      else anytime.push(t);
    }

    ddl.sort((a, b) => {
      if (a.item.Done !== b.item.Done) return a.item.Done ? 1 : -1;
      if (a.item.Pinned !== b.item.Pinned) return a.item.Pinned ? -1 : 1;
      if (a.badge.ts !== b.badge.ts) return a.badge.ts - b.badge.ts;
      return parseIsoMs(b.item.CreatedAt) - parseIsoMs(a.item.CreatedAt);
    });

    anytime.sort((a, b) => {
      if (a.Done !== b.Done) return a.Done ? 1 : -1;
      if (a.Pinned !== b.Pinned) return a.Pinned ? -1 : 1;
      return parseIsoMs(b.CreatedAt) - parseIsoMs(a.CreatedAt);
    });

    el("ddlCount").textContent = String(ddl.filter((x) => !x.item.Done).length);
    el("anytimeCount").textContent = String(anytime.filter((x) => !x.Done).length);

    const ddlEl = el("ddlList");
    ddlEl.innerHTML = "";
    if (ddl.length === 0) {
      const empty = document.createElement("div");
      empty.className = "glass-pill empty-pill";
      empty.textContent = "暂无 DDL";
      ddlEl.appendChild(empty);
    } else {
      for (const entry of ddl) ddlEl.appendChild(buildTodoRow(entry.item, entry.badge));
    }

    const anyEl = el("anytimeList");
    anyEl.innerHTML = "";
    if (anytime.length === 0) {
      const empty = document.createElement("div");
      empty.className = "glass-pill empty-pill";
      empty.textContent = "暂无 RightNow";
      anyEl.appendChild(empty);
    } else {
      for (const t of anytime) anyEl.appendChild(buildTodoRow(t, null));
    }
  }

  function buildTodoRow(item, badge) {
    const row = document.createElement("div");
    row.className = "glass-card row-card";

    const chk = document.createElement("button");
    chk.type = "button";
    chk.className = "check-btn" + (item.Done ? " done" : "");
    chk.textContent = item.Done ? "✓" : "";
    chk.addEventListener("click", () => {
      item.Done = !item.Done;
      item.UpdatedAt = new Date().toISOString();
      pushTodo(item);
    });
    row.appendChild(chk);

    const text = document.createElement("div");
    text.className = "row-text" + (item.Done ? " done" : "");
    text.textContent = item.Text;
    text.addEventListener("click", () => openDateModal(item.Id, item.DueDate));
    row.appendChild(text);

    if (badge) {
      const b = document.createElement("button");
      b.type = "button";
      b.className = "badge " + (item.Done ? "normal" : badge.cls);
      b.textContent = badge.text;
      b.addEventListener("click", () => openDateModal(item.Id, item.DueDate));
      row.appendChild(b);
    }

    const del = document.createElement("button");
    del.type = "button";
    del.className = "row-del";
    del.textContent = "×";
    del.addEventListener("click", () => {
      item.Deleted = true;
      item.UpdatedAt = new Date().toISOString();
      pushTodo(item);
    });
    row.appendChild(del);

    return row;
  }

  function updatePendingDateBtn() {
    const btn = el("newDateBtn");
    if (state.pendingDueDate) {
      const parts = state.pendingDueDate.split("-");
      btn.textContent = `${parseInt(parts[1], 10)}/${parseInt(parts[2], 10)}`;
      btn.classList.add("active");
    } else {
      btn.textContent = "日期";
      btn.classList.remove("active");
    }
  }

  function openDateModal(targetId, currentDate) {
    state.dateModalTargetId = targetId;
    el("datePickerInput").value = currentDate || "";
    el("dateModal").classList.remove("hidden");
  }

  function applyDateModalValue(dueDate) {
    el("dateModal").classList.add("hidden");
    if (state.dateModalTargetId) {
      const target = state.todos.find((t) => t.Id === state.dateModalTargetId);
      if (target) {
        target.DueDate = dueDate;
        target.UpdatedAt = new Date().toISOString();
        pushTodo(target);
      }
      state.dateModalTargetId = null;
      return;
    }
    state.pendingDueDate = dueDate;
    updatePendingDateBtn();
  }

  function getNote(tab) {
    let n = state.notes.find((x) => x.Tab === tab);
    if (!n) {
      n = { Tab: tab, Content: "", UpdatedAt: "" };
      state.notes.push(n);
    }
    return n;
  }

  function updateNoteSegVisual() {
    const idx = Math.max(0, NOTE_TABS.indexOf(state.activeTab));
    el("noteThumb").style.transform = `translateX(${idx * 52}px)`;
    document.querySelectorAll("#noteSeg .seg-btn").forEach((btn) => {
      btn.classList.toggle("active", btn.dataset.tab === state.activeTab);
    });
  }

  function renderActiveNoteIfIdle() {
    const editor = el("notesEditor");
    if (state.noteDirty) return;
    const note = getNote(state.activeTab);
    if (editor.value !== note.Content) {
      editor.value = note.Content || "";
    }
  }

  async function saveActiveNote() {
    clearTimeout(state.noteTimer);
    const note = getNote(state.activeTab);
    note.Content = el("notesEditor").value;
    note.UpdatedAt = new Date().toISOString();
    state.noteDirty = false;
    saveCache();
    el("noteStatus").textContent = "保存中...";
    setSyncDot("syncing");
    try {
      const res = await apiFetch("/api/note", {
        method: "PUT",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(note)
      });
      if (!res.ok) throw new Error("HTTP " + res.status);
      el("noteStatus").textContent = "已保存";
      setSyncDot("");
    } catch {
      el("noteStatus").textContent = "离线";
      setSyncDot("offline");
    }
  }

  function switchNoteTab(tab) {
    if (tab === state.activeTab) return;
    if (state.noteDirty) saveActiveNote();
    state.activeTab = tab;
    localStorage.setItem(LS_TAB, tab);
    updateNoteSegVisual();
    el("notesEditor").value = getNote(tab).Content || "";
    el("noteStatus").textContent = "已保存";
  }

  async function loadThumbUrl(name, sha) {
    const cacheKey = `${name}:${sha}`;
    if (state.thumbUrls.has(cacheKey)) {
      return state.thumbUrls.get(cacheKey);
    }
    const res = await apiFetch("/api/inbox/file?name=" + encodeURIComponent(name));
    if (!res.ok) return null;
    const blob = await res.blob();
    const url = URL.createObjectURL(blob);
    state.thumbUrls.set(cacheKey, url);
    return url;
  }

  function renderInbox() {
    const active = state.inbox.filter((f) => !f.Deleted);
    el("inboxCount").textContent = String(active.length);
    const list = el("inboxList");
    list.innerHTML = "";
    if (active.length === 0) {
      const empty = document.createElement("div");
      empty.className = "glass-pill empty-pill";
      empty.textContent = "暂无已同步文件";
      list.appendChild(empty);
      return;
    }

    for (const f of active) {
      const row = document.createElement("div");
      row.className = "glass-card row-card";

      const isImg = isImageName(f.Name);
      if (isImg) {
        const img = document.createElement("img");
        img.className = "thumb";
        img.alt = f.Name;
        loadThumbUrl(f.Name, f.Sha256).then((u) => { if (u) img.src = u; }).catch(() => {});
        img.addEventListener("click", () => openFilePreview(f));
        row.appendChild(img);
      } else {
        const dot = f.Name.lastIndexOf(".");
        const ext = dot >= 0 ? f.Name.slice(dot + 1, dot + 5).toUpperCase() : "FILE";
        const badge = document.createElement("div");
        badge.className = "file-icon";
        badge.textContent = ext;
        row.appendChild(badge);
      }

      const meta = document.createElement("div");
      meta.className = "file-meta";
      const nameDiv = document.createElement("div");
      nameDiv.className = "file-name";
      nameDiv.textContent = f.Name;
      const subDiv = document.createElement("div");
      subDiv.className = "file-sub";
      subDiv.textContent = `${formatSize(f.Size)} · ${f.UpdatedAt ? f.UpdatedAt.slice(5, 16).replace("T", " ") : ""}`;
      meta.appendChild(nameDiv);
      meta.appendChild(subDiv);
      meta.addEventListener("click", () => isImg ? openFilePreview(f) : downloadInboxFile(f));
      row.appendChild(meta);

      const del = document.createElement("button");
      del.type = "button";
      del.className = "row-del";
      del.textContent = "×";
      del.addEventListener("click", async () => {
        setSyncDot("syncing");
        try {
          const ts = new Date().toISOString();
          const res = await apiFetch(`/api/inbox/file?name=${encodeURIComponent(f.Name)}&updatedAt=${encodeURIComponent(ts)}`, {
            method: "DELETE"
          });
          if (!res.ok) throw new Error("HTTP " + res.status);
          f.Deleted = true;
          saveCache();
          renderInbox();
          setSyncDot("");
          showToast("已删除");
        } catch {
          setSyncDot("offline");
          showToast("删除失败");
        }
      });
      row.appendChild(del);

      list.appendChild(row);
    }
  }

  async function openFilePreview(f) {
    try {
      const url = await loadThumbUrl(f.Name, f.Sha256);
      if (!url) return showToast("预览加载失败");
      el("previewName").textContent = f.Name;
      el("previewImg").src = url;
      const dl = el("previewDownload");
      dl.href = url;
      dl.download = f.Name;
      el("previewModal").classList.remove("hidden");
    } catch {
      showToast("预览加载失败");
    }
  }

  async function downloadInboxFile(f) {
    try {
      const url = await loadThumbUrl(f.Name, f.Sha256);
      if (!url) return showToast("下载失败");
      const a = document.createElement("a");
      a.href = url;
      a.download = f.Name;
      document.body.appendChild(a);
      a.click();
      a.remove();
    } catch {
      showToast("下载失败");
    }
  }

  async function compressImageIfNeeded(file) {
    if (!file.type.startsWith("image/") || file.size <= COMPRESS_THRESHOLD) {
      return { blob: file, name: file.name, type: file.type || "application/octet-stream" };
    }
    const bitmap = await createImageBitmap(file);
    const maxDim = 1600;
    const scale = Math.min(1, maxDim / Math.max(bitmap.width, bitmap.height));
    const canvas = document.createElement("canvas");
    canvas.width = Math.max(1, Math.round(bitmap.width * scale));
    canvas.height = Math.max(1, Math.round(bitmap.height * scale));
    const ctx = canvas.getContext("2d");
    ctx.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
    const jpegBlob = await new Promise((resolve) => canvas.toBlob(resolve, "image/jpeg", 0.82));
    const base = file.name.replace(/\.[^.]+$/, "");
    return { blob: jpegBlob, name: `${base}.jpg`, type: "image/jpeg" };
  }

  async function uploadFiles(files) {
    let ok = 0;
    for (const file of files) {
      try {
        const prepared = await compressImageIfNeeded(file);
        if (!prepared.blob || prepared.blob.size > MAX_FILE_BYTES) {
          showToast(`${file.name} 超过 2 MB 上限`);
          continue;
        }
        setSyncDot("syncing");
        const ts = new Date().toISOString();
        const res = await apiFetch(`/api/inbox/file?name=${encodeURIComponent(prepared.name)}&updatedAt=${encodeURIComponent(ts)}`, {
          method: "PUT",
          headers: { "Content-Type": prepared.type },
          body: prepared.blob
        });
        if (!res.ok) throw new Error("HTTP " + res.status);
        ok++;
      } catch {
        showToast(`${file.name} 上传失败`);
      }
    }
    if (ok > 0) {
      showToast(`已上传 ${ok} 个文件`);
      await pullState(true);
    }
  }

  function openTokenModal(errMsg) {
    el("apiUrlInput").value = state.apiUrl;
    el("tokenInput").value = state.token;
    const err = el("tokenErr");
    if (errMsg) {
      err.textContent = errMsg;
      err.classList.remove("hidden");
    } else {
      err.classList.add("hidden");
    }
    el("tokenModal").classList.remove("hidden");
  }

  function bindEvents() {
    document.querySelectorAll(".nav-btn").forEach((btn) => {
      btn.addEventListener("click", () => {
        const target = btn.dataset.view;
        document.querySelectorAll(".nav-btn").forEach((b) => b.classList.toggle("active", b === btn));
        document.querySelectorAll(".view").forEach((v) => v.classList.toggle("active", v.id === "view" + target));
      });
    });

    el("syncBtn").addEventListener("click", () => pullState(false));
    el("settingsBtn").addEventListener("click", () => openTokenModal(""));

    el("installBtn").addEventListener("click", async () => {
      if (!state.deferredInstall) return;
      state.deferredInstall.prompt();
      const choice = await state.deferredInstall.userChoice.catch(() => null);
      state.deferredInstall = null;
      el("installBtn").classList.add("hidden");
      if (choice && choice.outcome === "accepted") {
        showToast("正在安装到桌面");
      }
    });

    window.addEventListener("beforeinstallprompt", (e) => {
      e.preventDefault();
      state.deferredInstall = e;
      el("installBtn").classList.remove("hidden");
    });

    window.addEventListener("appinstalled", () => {
      state.deferredInstall = null;
      el("installBtn").classList.add("hidden");
      showToast("已安装到桌面");
    });

    el("todoAddForm").addEventListener("submit", (e) => {
      e.preventDefault();
      const raw = el("todoInput").value.trim();
      if (!raw) return;
      let text = raw;
      let due = state.pendingDueDate;
      if (!due) {
        const parsed = parseInlineDate(raw);
        text = parsed.text;
        due = parsed.dueDate;
      }
      const now = new Date().toISOString();
      const item = {
        Id: genId(),
        Text: text,
        Done: false,
        Pinned: false,
        DueDate: due,
        CreatedAt: now,
        UpdatedAt: now,
        Deleted: false
      };
      state.todos.push(item);
      el("todoInput").value = "";
      state.pendingDueDate = null;
      updatePendingDateBtn();
      pushTodo(item);
    });

    el("newDateBtn").addEventListener("click", () => openDateModal(null, state.pendingDueDate));
    el("clearDoneBtn").addEventListener("click", async () => {
      const doneItems = state.todos.filter((t) => !t.Deleted && t.Done);
      if (doneItems.length === 0) return;
      const now = new Date().toISOString();
      for (const item of doneItems) {
        item.Deleted = true;
        item.UpdatedAt = now;
      }
      saveCache();
      renderTodos();
      try {
        const res = await apiFetch("/api/sync", {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({ Todos: doneItems, Notes: [] })
        });
        if (res.ok) applyRemoteState(await res.json());
        showToast("已清理已完成");
      } catch {
        showToast("离线，稍后同步");
      }
    });

    document.querySelectorAll("#noteSeg .seg-btn").forEach((btn) => {
      btn.addEventListener("click", () => switchNoteTab(btn.dataset.tab));
    });

    el("notesEditor").addEventListener("input", () => {
      state.noteDirty = true;
      el("noteStatus").textContent = "保存中...";
      clearTimeout(state.noteTimer);
      state.noteTimer = setTimeout(saveActiveNote, 600);
    });

    el("fileInput").addEventListener("change", (e) => {
      if (e.target.files && e.target.files.length > 0) {
        uploadFiles(Array.from(e.target.files));
        e.target.value = "";
      }
    });

    document.querySelectorAll("#dateModal [data-offset]").forEach((btn) => {
      btn.addEventListener("click", () => {
        const off = btn.dataset.offset;
        if (off === "clear") return applyDateModalValue(null);
        const d = new Date();
        d.setHours(0, 0, 0, 0);
        d.setDate(d.getDate() + parseInt(off, 10));
        applyDateModalValue(formatDateYmd(d));
      });
    });

    el("dateCancelBtn").addEventListener("click", () => el("dateModal").classList.add("hidden"));
    el("dateOkBtn").addEventListener("click", () => applyDateModalValue(el("datePickerInput").value || null));

    el("tokenCancelBtn").addEventListener("click", () => el("tokenModal").classList.add("hidden"));
    el("tokenSaveBtn").addEventListener("click", async () => {
      const url = el("apiUrlInput").value.trim().replace(/\/+$/, "");
      const token = el("tokenInput").value.trim();
      if (!url || !token) {
        el("tokenErr").textContent = "请填写接口地址和口令";
        el("tokenErr").classList.remove("hidden");
        return;
      }
      state.apiUrl = url;
      state.token = token;
      localStorage.setItem(LS_URL, url);
      localStorage.setItem(LS_TOKEN, token);
      el("tokenModal").classList.add("hidden");
      await pullState(false);
    });

    el("previewCloseBtn").addEventListener("click", () => el("previewModal").classList.add("hidden"));
    document.querySelectorAll(".modal").forEach((m) => {
      m.addEventListener("click", (e) => {
        if (e.target === m) m.classList.add("hidden");
      });
    });

    document.addEventListener("visibilitychange", () => {
      if (document.visibilityState === "visible" && state.token) {
        pullState(true);
      }
    });
  }

  function init() {
    loadCache();
    updateClock();
    setInterval(updateClock, 15000);
    updateNoteSegVisual();
    renderTodos();
    renderActiveNoteIfIdle();
    renderInbox();
    bindEvents();

    if ("serviceWorker" in navigator) {
      navigator.serviceWorker.register("/sw.js").catch(() => {});
    }

    if (state.token) {
      pullState(true);
    } else {
      openTokenModal("");
    }
    setInterval(() => {
      if (document.visibilityState === "visible" && state.token && !state.noteDirty) {
        pullState(true);
      }
    }, 30000);
  }

  init();
})();
