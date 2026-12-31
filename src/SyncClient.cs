using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace JustFrame.DeskTray
{
    [DataContract]
    internal class RemoteNoteDto
    {
        [DataMember]
        public string Tab;

        [DataMember]
        public string Content;

        [DataMember]
        public string UpdatedAt;
    }

#pragma warning disable 0649
    [DataContract]
    internal class RemoteInboxDto
    {
        [DataMember]
        public string Name;

        [DataMember]
        public string MimeType;

        [DataMember]
        public long Size;

        [DataMember]
        public string Sha256;

        [DataMember]
        public string UpdatedAt;

        [DataMember]
        public bool Deleted;
    }

    [DataContract]
    internal class SyncPushPayload
    {
        [DataMember]
        public List<TodoItem> Todos;

        [DataMember]
        public List<RemoteNoteDto> Notes;
    }

    [DataContract]
    internal class SyncStateResponse
    {
        [DataMember]
        public string ServerTime;

        [DataMember]
        public List<TodoItem> Todos;

        [DataMember]
        public List<RemoteNoteDto> Notes;

        [DataMember]
        public List<RemoteInboxDto> Inbox;
    }
#pragma warning restore 0649

    internal class SyncResult
    {
        public bool Ok;
        public string Message;
        public bool TodosChanged;
        public bool NotesChanged;
        public bool InboxChanged;
        public List<TodoItem> MergedTodos;
    }

    /* 桌面端本地优先与 Cloudflare Worker / D1 双向同步客户端 */
    internal class SyncClient
    {
        private const long MaxSyncFileBytes = 2L * 1024L * 1024L;
        private readonly DataStore _store;
        private readonly object _syncLock = new object();
        private int _runningFlag;

        static SyncClient()
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
        }

        public SyncClient(DataStore store)
        {
            _store = store;
        }

        public void RunAsync(string baseUrl, string token, List<TodoItem> todosSnapshot, Action<SyncResult> onCompleted)
        {
            if (string.IsNullOrEmpty(baseUrl) || string.IsNullOrEmpty(token))
            {
                return;
            }
            if (Interlocked.CompareExchange(ref _runningFlag, 1, 0) != 0)
            {
                return;
            }

            List<TodoItem> copyTodos = CloneTodos(todosSnapshot);
            ThreadPool.QueueUserWorkItem(delegate
            {
                SyncResult result;
                try
                {
                    lock (_syncLock)
                    {
                        result = ExecuteSync(baseUrl.Trim().TrimEnd('/'), token.Trim(), copyTodos);
                    }
                }
                catch (Exception ex)
                {
                    _store.LogError(ex);
                    result = new SyncResult();
                    result.Ok = false;
                    result.Message = ex.Message;
                }
                finally
                {
                    Interlocked.Exchange(ref _runningFlag, 0);
                }

                if (onCompleted != null)
                {
                    onCompleted(result);
                }
            });
        }

        private SyncResult ExecuteSync(string baseUrl, string token, List<TodoItem> localTodos)
        {
            SyncResult res = new SyncResult();
            SyncState state = _store.LoadSyncState();

            List<RemoteNoteDto> localNotes = new List<RemoteNoteDto>();
            Dictionary<string, NoteSyncRecord> noteRecMap = new Dictionary<string, NoteSyncRecord>(StringComparer.Ordinal);
            foreach (NoteSyncRecord rec in state.NoteRecords)
            {
                if (rec != null && !string.IsNullOrEmpty(rec.Tab))
                {
                    noteRecMap[rec.Tab] = rec;
                }
            }

            Dictionary<string, string> localNoteHashMap = new Dictionary<string, string>(StringComparer.Ordinal);
            Dictionary<string, string> localNoteContentMap = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string tab in DataStore.NoteTabs)
            {
                string content = _store.LoadNotes(tab);
                string hash = ComputeSha256Hex(Encoding.UTF8.GetBytes(content));
                localNoteHashMap[tab] = hash;
                localNoteContentMap[tab] = content;

                NoteSyncRecord rec;
                if (!noteRecMap.TryGetValue(tab, out rec))
                {
                    rec = new NoteSyncRecord();
                    rec.Tab = tab;
                    rec.Sha256 = hash;
                    string path = _store.GetNotePath(tab);
                    DateTime mtimeUtc = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.UtcNow;
                    rec.UpdatedAt = TodoItem.FormatUtcIso(mtimeUtc);
                    noteRecMap[tab] = rec;
                }
                else if (!string.Equals(rec.Sha256, hash, StringComparison.Ordinal))
                {
                    rec.Sha256 = hash;
                    rec.UpdatedAt = TodoItem.FormatUtcIso(DateTime.UtcNow);
                }

                if (!string.IsNullOrEmpty(content) || !string.IsNullOrEmpty(rec.UpdatedAt))
                {
                    RemoteNoteDto dto = new RemoteNoteDto();
                    dto.Tab = tab;
                    dto.Content = content;
                    dto.UpdatedAt = rec.UpdatedAt;
                    localNotes.Add(dto);
                }
            }

            SyncPushPayload payload = new SyncPushPayload();
            payload.Todos = localTodos;
            payload.Notes = localNotes;

            SyncStateResponse remote = PostJson<SyncPushPayload, SyncStateResponse>(baseUrl + "/api/sync", token, payload);
            if (remote == null)
            {
                throw new InvalidOperationException("云端返回空响应");
            }

            /* 合并待办（LWW 按 UpdatedAt） */
            Dictionary<string, TodoItem> localTodoMap = new Dictionary<string, TodoItem>(StringComparer.Ordinal);
            foreach (TodoItem t in localTodos)
            {
                localTodoMap[t.Id] = t;
            }
            bool todosChanged = false;
            List<TodoItem> mergedTodos = new List<TodoItem>();
            if (remote.Todos != null)
            {
                foreach (TodoItem rt in remote.Todos)
                {
                    if (rt == null || string.IsNullOrEmpty(rt.Id))
                    {
                        continue;
                    }
                    TodoItem lt;
                    if (!localTodoMap.TryGetValue(rt.Id, out lt))
                    {
                        mergedTodos.Add(rt);
                        todosChanged = true;
                        continue;
                    }
                    mergedTodos.Add(rt);
                    if (lt.Done != rt.Done
                        || lt.Pinned != rt.Pinned
                        || lt.Deleted != rt.Deleted
                        || !string.Equals(lt.Text, rt.Text, StringComparison.Ordinal)
                        || !string.Equals(lt.DueDate, rt.DueDate, StringComparison.Ordinal)
                        || ParseUtcTicks(rt.UpdatedAt) > ParseUtcTicks(lt.UpdatedAt))
                    {
                        todosChanged = true;
                    }
                }
            }
            if (todosChanged)
            {
                _store.SaveTodos(mergedTodos);
                res.TodosChanged = true;
                res.MergedTodos = mergedTodos;
            }

            /* 合并三份思路 md */
            bool notesChanged = false;
            if (remote.Notes != null)
            {
                foreach (RemoteNoteDto rn in remote.Notes)
                {
                    if (rn == null || string.IsNullOrEmpty(rn.Tab))
                    {
                        continue;
                    }
                    string remoteContent = rn.Content != null ? rn.Content : string.Empty;
                    string remoteHash = ComputeSha256Hex(Encoding.UTF8.GetBytes(remoteContent));
                    string localHash;
                    localNoteHashMap.TryGetValue(rn.Tab, out localHash);
                    NoteSyncRecord rec;
                    noteRecMap.TryGetValue(rn.Tab, out rec);

                    if (!string.IsNullOrEmpty(rn.UpdatedAt)
                        && !string.Equals(remoteHash, localHash, StringComparison.Ordinal)
                        && (rec == null || ParseUtcTicks(rn.UpdatedAt) >= ParseUtcTicks(rec.UpdatedAt)))
                    {
                        _store.SaveNotes(rn.Tab, remoteContent);
                        if (rec == null)
                        {
                            rec = new NoteSyncRecord();
                            rec.Tab = rn.Tab;
                            noteRecMap[rn.Tab] = rec;
                        }
                        rec.Sha256 = remoteHash;
                        rec.UpdatedAt = rn.UpdatedAt;
                        notesChanged = true;
                    }
                    else if (rec != null && !string.IsNullOrEmpty(rn.UpdatedAt) && ParseUtcTicks(rn.UpdatedAt) > ParseUtcTicks(rec.UpdatedAt))
                    {
                        rec.UpdatedAt = rn.UpdatedAt;
                    }
                }
            }
            state.NoteRecords = new List<NoteSyncRecord>(noteRecMap.Values);
            res.NotesChanged = notesChanged;

            /* 同步 inbox 轻量文件（单文件 <= 2 MB） */
            bool inboxChanged = ReconcileInbox(baseUrl, token, state, remote.Inbox);
            res.InboxChanged = inboxChanged;

            _store.SaveSyncState(state);
            res.Ok = true;
            res.Message = "已同步";
            return res;
        }

        private bool ReconcileInbox(string baseUrl, string token, SyncState state, List<RemoteInboxDto> remoteList)
        {
            bool changed = false;
            Dictionary<string, InboxSyncRecord> recMap = new Dictionary<string, InboxSyncRecord>(StringComparer.OrdinalIgnoreCase);
            foreach (InboxSyncRecord rec in state.InboxRecords)
            {
                if (rec != null && !string.IsNullOrEmpty(rec.Name))
                {
                    recMap[rec.Name] = rec;
                }
            }

            Dictionary<string, RemoteInboxDto> remoteMap = new Dictionary<string, RemoteInboxDto>(StringComparer.OrdinalIgnoreCase);
            if (remoteList != null)
            {
                foreach (RemoteInboxDto ri in remoteList)
                {
                    if (ri != null && !string.IsNullOrEmpty(ri.Name))
                    {
                        remoteMap[ri.Name] = ri;
                    }
                }
            }

            Dictionary<string, FileInfo> localFiles = new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase);
            if (Directory.Exists(_store.InboxDir))
            {
                foreach (string path in Directory.GetFiles(_store.InboxDir))
                {
                    FileInfo fi = new FileInfo(path);
                    if ((fi.Attributes & FileAttributes.Hidden) != 0 || fi.Name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    if (fi.Length <= 0 || fi.Length > MaxSyncFileBytes)
                    {
                        continue;
                    }
                    localFiles[fi.Name] = fi;
                }
            }

            /* 1) 上传本地新增或修改的文件 */
            foreach (KeyValuePair<string, FileInfo> kv in localFiles)
            {
                FileInfo fi = kv.Value;
                byte[] bytes = File.ReadAllBytes(fi.FullName);
                string hash = ComputeSha256Hex(bytes);
                string localUpdatedAt = TodoItem.FormatUtcIso(fi.LastWriteTimeUtc);

                RemoteInboxDto ri;
                remoteMap.TryGetValue(fi.Name, out ri);
                InboxSyncRecord prev;
                recMap.TryGetValue(fi.Name, out prev);

                if (ri != null && ri.Deleted && ParseUtcTicks(ri.UpdatedAt) >= ParseUtcTicks(localUpdatedAt))
                {
                    InboxEntry delEntry = new InboxEntry();
                    delEntry.FullPath = fi.FullName;
                    delEntry.IsDirectory = false;
                    _store.SendToRecycleBin(delEntry);
                    recMap[fi.Name] = CreateInboxRec(fi.Name, string.Empty, ri.UpdatedAt, true);
                    changed = true;
                    continue;
                }

                if (ri != null && !ri.Deleted && string.Equals(ri.Sha256, hash, StringComparison.Ordinal))
                {
                    recMap[fi.Name] = CreateInboxRec(fi.Name, hash, ri.UpdatedAt, false);
                    continue;
                }

                if (ri == null || ri.Deleted || ParseUtcTicks(localUpdatedAt) > ParseUtcTicks(ri.UpdatedAt) || (prev != null && !string.Equals(prev.Sha256, hash, StringComparison.Ordinal)))
                {
                    string uploadUrl = baseUrl + "/api/inbox/file?name=" + Uri.EscapeDataString(fi.Name) + "&updatedAt=" + Uri.EscapeDataString(localUpdatedAt);
                    PutBytes(uploadUrl, token, GuessMimeType(fi.Name), bytes);
                    recMap[fi.Name] = CreateInboxRec(fi.Name, hash, localUpdatedAt, false);
                }
            }

            /* 2) 下载云端新增或更新的文件 */
            foreach (KeyValuePair<string, RemoteInboxDto> kv in remoteMap)
            {
                RemoteInboxDto ri = kv.Value;
                if (ri.Deleted)
                {
                    continue;
                }
                FileInfo localFi;
                localFiles.TryGetValue(ri.Name, out localFi);
                InboxSyncRecord prev;
                recMap.TryGetValue(ri.Name, out prev);

                /* 本地曾同步过且现在已删除 -> 推送删除到云端 */
                if (localFi == null && prev != null && !prev.Deleted && ParseUtcTicks(prev.UpdatedAt) >= ParseUtcTicks(ri.UpdatedAt))
                {
                    string delTs = TodoItem.FormatUtcIso(DateTime.UtcNow);
                    string delUrl = baseUrl + "/api/inbox/file?name=" + Uri.EscapeDataString(ri.Name) + "&updatedAt=" + Uri.EscapeDataString(delTs);
                    DeleteRequest(delUrl, token);
                    recMap[ri.Name] = CreateInboxRec(ri.Name, string.Empty, delTs, true);
                    continue;
                }

                bool needDownload = localFi == null;
                if (!needDownload && ParseUtcTicks(ri.UpdatedAt) > ParseUtcTicks(TodoItem.FormatUtcIso(localFi.LastWriteTimeUtc)))
                {
                    needDownload = true;
                }
                if (!needDownload)
                {
                    continue;
                }

                string getUrl = baseUrl + "/api/inbox/file?name=" + Uri.EscapeDataString(ri.Name);
                byte[] downloaded = GetBytes(getUrl, token);
                if (downloaded != null && downloaded.Length > 0)
                {
                    DateTime remoteUtc = ParseUtcDate(ri.UpdatedAt);
                    _store.SaveInboxFileBytes(ri.Name, downloaded, remoteUtc);
                    recMap[ri.Name] = CreateInboxRec(ri.Name, ComputeSha256Hex(downloaded), ri.UpdatedAt, false);
                    changed = true;
                }
            }

            state.InboxRecords = new List<InboxSyncRecord>(recMap.Values);
            return changed;
        }

        private static InboxSyncRecord CreateInboxRec(string name, string sha, string updatedAt, bool deleted)
        {
            InboxSyncRecord rec = new InboxSyncRecord();
            rec.Name = name;
            rec.Sha256 = sha;
            rec.UpdatedAt = updatedAt;
            rec.Deleted = deleted;
            return rec;
        }

        private static List<TodoItem> CloneTodos(List<TodoItem> source)
        {
            List<TodoItem> list = new List<TodoItem>();
            if (source == null)
            {
                return list;
            }
            foreach (TodoItem t in source)
            {
                if (t == null) continue;
                TodoItem c = new TodoItem();
                c.Id = t.Id;
                c.Text = t.Text;
                c.Done = t.Done;
                c.Pinned = t.Pinned;
                c.CreatedAt = t.CreatedAt;
                c.UpdatedAt = t.UpdatedAt;
                c.DueDate = t.DueDate;
                c.Deleted = t.Deleted;
                list.Add(c);
            }
            return list;
        }

        private static long ParseUtcTicks(string iso)
        {
            if (string.IsNullOrEmpty(iso))
            {
                return 0L;
            }
            DateTime dt;
            if (DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out dt))
            {
                return dt.ToUniversalTime().Ticks;
            }
            return 0L;
        }

        private static DateTime ParseUtcDate(string iso)
        {
            DateTime dt;
            if (DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out dt))
            {
                return dt.ToUniversalTime();
            }
            return DateTime.UtcNow;
        }

        private static string ComputeSha256Hex(byte[] bytes)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] digest = sha.ComputeHash(bytes);
                StringBuilder sb = new StringBuilder(digest.Length * 2);
                foreach (byte b in digest)
                {
                    sb.Append(b.ToString("x2"));
                }
                return sb.ToString();
            }
        }

        private static string GuessMimeType(string name)
        {
            string ext = Path.GetExtension(name);
            if (string.IsNullOrEmpty(ext)) return "application/octet-stream";
            switch (ext.ToLowerInvariant())
            {
                case ".png": return "image/png";
                case ".jpg":
                case ".jpeg": return "image/jpeg";
                case ".gif": return "image/gif";
                case ".webp": return "image/webp";
                case ".bmp": return "image/bmp";
                case ".txt": return "text/plain; charset=utf-8";
                case ".md": return "text/markdown; charset=utf-8";
                case ".pdf": return "application/pdf";
                default: return "application/octet-stream";
            }
        }

        private static TResp PostJson<TReq, TResp>(string url, string token, TReq body) where TResp : class
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.Timeout = 15000;
            req.ContentType = "application/json; charset=utf-8";
            req.Headers["Authorization"] = "Bearer " + token;

            byte[] payloadBytes;
            using (MemoryStream ms = new MemoryStream())
            {
                DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(TReq));
                ser.WriteObject(ms, body);
                payloadBytes = ms.ToArray();
            }
            req.ContentLength = payloadBytes.Length;
            using (Stream rs = req.GetRequestStream())
            {
                rs.Write(payloadBytes, 0, payloadBytes.Length);
            }

            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            {
                DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(TResp));
                return ser.ReadObject(s) as TResp;
            }
        }

        private static void PutBytes(string url, string token, string contentType, byte[] bytes)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "PUT";
            req.Timeout = 25000;
            req.ContentType = contentType;
            req.Headers["Authorization"] = "Bearer " + token;
            req.ContentLength = bytes.Length;
            using (Stream rs = req.GetRequestStream())
            {
                rs.Write(bytes, 0, bytes.Length);
            }
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            {
            }
        }

        private static byte[] GetBytes(string url, string token)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = 25000;
            req.Headers["Authorization"] = "Bearer " + token;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (MemoryStream ms = new MemoryStream())
            {
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }

        private static void DeleteRequest(string url, string token)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "DELETE";
            req.Timeout = 15000;
            req.Headers["Authorization"] = "Bearer " + token;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            {
            }
        }
    }
}
