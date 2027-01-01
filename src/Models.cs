using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.VisualBasic.FileIO;

namespace JustFrame.DeskTray
{
    [DataContract]
    internal class AppConfig
    {
        [DataMember]
        public double Left;

        [DataMember]
        public double Top;

        [DataMember]
        public double Width;

        [DataMember]
        public double Height;

        [DataMember]
        public int TintAlpha;

        [DataMember]
        public int BaseR;

        [DataMember]
        public int BaseG;

        [DataMember]
        public int BaseB;

        [DataMember]
        public string DropMode;

        [DataMember]
        public bool IsLocked;

        [DataMember]
        public double TodoRowRatio;

        [DataMember]
        public double NotesRowRatio;

        [DataMember]
        public double InboxRowRatio;

        [DataMember]
        public double LeftColRatio;

        [DataMember]
        public double RightColRatio;

        [DataMember]
        public double TodoDdlRowRatio;

        [DataMember]
        public double TodoAnytimeRowRatio;

        [DataMember]
        public string ActiveNoteTab;

        [DataMember]
        public string SyncUrl;

        [DataMember]
        public string SyncToken;

        [DataMember]
        public bool SyncEnabled;

        public AppConfig()
        {
            Left = 864;
            Top = 26;
            Width = 598;
            Height = 560;
            TintAlpha = 36;
            BaseR = 248;
            BaseG = 240;
            BaseB = 226;
            DropMode = "move";
            IsLocked = false;
            TodoRowRatio = 1.2;
            NotesRowRatio = 1.0;
            InboxRowRatio = 1.1;
            LeftColRatio = 0.77;
            RightColRatio = 1.23;
            TodoDdlRowRatio = 1.45;
            TodoAnytimeRowRatio = 1.0;
            ActiveNoteTab = DataStore.NoteTabs[0];
            SyncUrl = "https://api.justframe.dev";
            SyncToken = string.Empty;
            SyncEnabled = false;
        }

        public void Normalize()
        {
            if (Width < 520) Width = 598;
            if (Height < 360) Height = 560;
            if (TintAlpha < 0 || TintAlpha > 216) TintAlpha = 36;
            if (BaseR < 0 || BaseR > 255) BaseR = 248;
            if (BaseG < 0 || BaseG > 255) BaseG = 240;
            if (BaseB < 0 || BaseB > 255) BaseB = 226;
            if (DropMode != "move" && DropMode != "copy") DropMode = "move";
            if (TodoRowRatio < 0.2) TodoRowRatio = 1.2;
            if (NotesRowRatio < 0.2) NotesRowRatio = 1.0;
            if (InboxRowRatio < 0.2) InboxRowRatio = 1.1;
            if (LeftColRatio < 0.2) LeftColRatio = 0.77;
            if (RightColRatio < 0.2) RightColRatio = 1.23;
            if (TodoDdlRowRatio < 0.2) TodoDdlRowRatio = 1.45;
            if (TodoAnytimeRowRatio < 0.2) TodoAnytimeRowRatio = 1.0;
            ActiveNoteTab = DataStore.NormalizeNoteTab(ActiveNoteTab);
            if (string.IsNullOrEmpty(SyncUrl)) SyncUrl = "https://api.justframe.dev";
            SyncUrl = SyncUrl.Trim().TrimEnd('/');
            if (SyncToken == null) SyncToken = string.Empty;
        }
    }

    [DataContract]
    internal class TodoItem
    {
        [DataMember]
        public string Id;

        [DataMember]
        public string Text;

        [DataMember]
        public bool Done;

        [DataMember]
        public bool Pinned;

        [DataMember]
        public string CreatedAt;

        [DataMember]
        public string DueDate;

        [DataMember]
        public string UpdatedAt;

        [DataMember]
        public bool Deleted;

        private static readonly Regex TrailingDaysRegex = new Regex(@"\s+@(\d{1,4})[dD]$", RegexOptions.Compiled);
        private static readonly Regex TrailingFullDateRegex = new Regex(@"\s+@(\d{4})-(\d{1,2})-(\d{1,2})$", RegexOptions.Compiled);
        private static readonly Regex TrailingShortDateRegex = new Regex(@"\s+@(\d{1,2})[./-](\d{1,2})$", RegexOptions.Compiled);

        public TodoItem()
        {
            Id = Guid.NewGuid().ToString("N");
            Text = string.Empty;
            CreatedAt = FormatUtcIso(DateTime.UtcNow);
            UpdatedAt = CreatedAt;
            DueDate = null;
            Deleted = false;
        }

        public static string FormatUtcIso(DateTime utc)
        {
            return utc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
        }

        public void Touch()
        {
            UpdatedAt = FormatUtcIso(DateTime.UtcNow);
        }

        public static bool TryParseDueDate(string dueDate, out DateTime dt)
        {
            dt = DateTime.MinValue;
            if (string.IsNullOrEmpty(dueDate))
            {
                return false;
            }
            return DateTime.TryParseExact(dueDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt);
        }

        /* 解析待办末尾可选日期简写：@3d / @2027-01-15 / @1/15 / @1.15 */
        public static bool TryExtractInlineDate(string rawText, out string cleanText, out string dueDate)
        {
            cleanText = rawText;
            dueDate = null;
            if (string.IsNullOrEmpty(rawText))
            {
                return false;
            }

            Match mDays = TrailingDaysRegex.Match(rawText);
            if (mDays.Success)
            {
                int days;
                if (int.TryParse(mDays.Groups[1].Value, out days) && days >= 0 && days <= 3650)
                {
                    cleanText = rawText.Substring(0, mDays.Index).Trim();
                    if (!string.IsNullOrEmpty(cleanText))
                    {
                        dueDate = DateTime.Today.AddDays(days).ToString("yyyy-MM-dd");
                        return true;
                    }
                }
            }

            Match mFull = TrailingFullDateRegex.Match(rawText);
            if (mFull.Success)
            {
                int y, mo, d;
                if (int.TryParse(mFull.Groups[1].Value, out y)
                    && int.TryParse(mFull.Groups[2].Value, out mo)
                    && int.TryParse(mFull.Groups[3].Value, out d))
                {
                    try
                    {
                        DateTime dt = new DateTime(y, mo, d);
                        cleanText = rawText.Substring(0, mFull.Index).Trim();
                        if (!string.IsNullOrEmpty(cleanText))
                        {
                            dueDate = dt.ToString("yyyy-MM-dd");
                            return true;
                        }
                    }
                    catch
                    {
                    }
                }
            }

            Match mShort = TrailingShortDateRegex.Match(rawText);
            if (mShort.Success)
            {
                int mo, d;
                if (int.TryParse(mShort.Groups[1].Value, out mo)
                    && int.TryParse(mShort.Groups[2].Value, out d))
                {
                    try
                    {
                        DateTime dt = new DateTime(DateTime.Today.Year, mo, d);
                        if (dt < DateTime.Today)
                        {
                            dt = new DateTime(DateTime.Today.Year + 1, mo, d);
                        }
                        cleanText = rawText.Substring(0, mShort.Index).Trim();
                        if (!string.IsNullOrEmpty(cleanText))
                        {
                            dueDate = dt.ToString("yyyy-MM-dd");
                            return true;
                        }
                    }
                    catch
                    {
                    }
                }
            }

            cleanText = rawText;
            return false;
        }
    }

    [DataContract]
    internal class NoteSyncRecord
    {
        [DataMember]
        public string Tab;

        [DataMember]
        public string UpdatedAt;

        [DataMember]
        public string Sha256;
    }

    [DataContract]
    internal class InboxSyncRecord
    {
        [DataMember]
        public string Name;

        [DataMember]
        public string Sha256;

        [DataMember]
        public string UpdatedAt;

        [DataMember]
        public bool Deleted;
    }

    [DataContract]
    internal class SyncState
    {
        [DataMember]
        public List<NoteSyncRecord> NoteRecords;

        [DataMember]
        public List<InboxSyncRecord> InboxRecords;

        public SyncState()
        {
            NoteRecords = new List<NoteSyncRecord>();
            InboxRecords = new List<InboxSyncRecord>();
        }

        public void Normalize()
        {
            if (NoteRecords == null) NoteRecords = new List<NoteSyncRecord>();
            if (InboxRecords == null) InboxRecords = new List<InboxSyncRecord>();
        }
    }

    internal class InboxEntry
    {
        public string Name;
        public string FullPath;
        public bool IsDirectory;
        public string SizeText;
        public string ModifiedText;
        public ImageSource Icon;
        public bool IsImage;
        public ImageSource Thumbnail;
    }

    /* 管理程序同级 data\ 目录下的配置、待办、笔记与真实 Inbox 文件夹 */
    internal class DataStore
    {
        public static readonly string[] NoteTabs = new string[] { "学业", "RM", "其他" };

        public string DataDir;
        public string ConfigPath;
        public string TodosPath;
        public string NotesPath;
        public string InboxDir;
        public string SyncStatePath;
        public string ErrorLogPath;

        public DataStore(string baseDir)
        {
            DataDir = Path.Combine(baseDir, "data");
            ConfigPath = Path.Combine(DataDir, "config.json");
            TodosPath = Path.Combine(DataDir, "todos.json");
            NotesPath = Path.Combine(DataDir, "notes.md");
            InboxDir = Path.Combine(DataDir, "inbox");
            SyncStatePath = Path.Combine(DataDir, "sync_state.json");
            ErrorLogPath = Path.Combine(DataDir, "error.log");
            EnsureLayout();
        }

        public static string NormalizeNoteTab(string tabName)
        {
            if (!string.IsNullOrEmpty(tabName))
            {
                foreach (string candidate in NoteTabs)
                {
                    if (string.Equals(candidate, tabName, StringComparison.Ordinal))
                    {
                        return candidate;
                    }
                }
            }
            return NoteTabs[0];
        }

        public string GetNotePath(string tabName)
        {
            return Path.Combine(DataDir, NormalizeNoteTab(tabName) + ".md");
        }

        public void EnsureLayout()
        {
            Directory.CreateDirectory(DataDir);
            Directory.CreateDirectory(InboxDir);

            /* 首次升级时将原有 notes.md 内容迁入 其他.md，原文件保留不删 */
            string otherPath = GetNotePath("其他");
            if (!File.Exists(otherPath) && File.Exists(NotesPath))
            {
                string legacyText = File.ReadAllText(NotesPath, Encoding.UTF8);
                if (!string.IsNullOrEmpty(legacyText))
                {
                    File.WriteAllText(otherPath, legacyText, new UTF8Encoding(false));
                }
            }

            foreach (string tab in NoteTabs)
            {
                string tabPath = GetNotePath(tab);
                if (!File.Exists(tabPath))
                {
                    File.WriteAllText(tabPath, string.Empty, new UTF8Encoding(false));
                }
            }
        }

        public AppConfig LoadConfig()
        {
            AppConfig cfg = LoadJson<AppConfig>(ConfigPath);
            if (cfg == null)
            {
                cfg = new AppConfig();
                SaveConfig(cfg);
            }
            else
            {
                cfg.Normalize();
            }
            return cfg;
        }

        public void SaveConfig(AppConfig config)
        {
            config.Normalize();
            SaveJson<AppConfig>(ConfigPath, config);
        }

        public List<TodoItem> LoadTodos()
        {
            List<TodoItem> items = LoadJson<List<TodoItem>>(TodosPath);
            if (items == null)
            {
                return new List<TodoItem>();
            }
            DateTime cutoff = DateTime.UtcNow.AddDays(-30);
            List<TodoItem> cleaned = new List<TodoItem>();
            foreach (TodoItem item in items)
            {
                if (item == null || string.IsNullOrEmpty(item.Id))
                {
                    continue;
                }
                DateTime createdDt;
                if (DateTime.TryParse(item.CreatedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out createdDt))
                {
                    item.CreatedAt = TodoItem.FormatUtcIso(createdDt);
                }
                else
                {
                    item.CreatedAt = TodoItem.FormatUtcIso(DateTime.UtcNow);
                }
                DateTime updatedDt;
                if (!string.IsNullOrEmpty(item.UpdatedAt)
                    && DateTime.TryParse(item.UpdatedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out updatedDt))
                {
                    item.UpdatedAt = TodoItem.FormatUtcIso(updatedDt);
                }
                else
                {
                    item.UpdatedAt = item.CreatedAt;
                    updatedDt = createdDt;
                }
                if (item.Deleted && updatedDt.ToUniversalTime() < cutoff)
                {
                    continue;
                }
                cleaned.Add(item);
            }
            return cleaned;
        }

        public void SaveTodos(List<TodoItem> items)
        {
            SaveJson<List<TodoItem>>(TodosPath, items);
        }

        public SyncState LoadSyncState()
        {
            SyncState st = LoadJson<SyncState>(SyncStatePath);
            if (st == null)
            {
                return new SyncState();
            }
            st.Normalize();
            return st;
        }

        public void SaveSyncState(SyncState state)
        {
            state.Normalize();
            SaveJson<SyncState>(SyncStatePath, state);
        }

        public void SaveInboxFileBytes(string name, byte[] bytes, DateTime utcModified)
        {
            Directory.CreateDirectory(InboxDir);
            string target = Path.Combine(InboxDir, name);
            string tmp = target + ".sync.tmp";
            File.WriteAllBytes(tmp, bytes);
            if (File.Exists(target))
            {
                File.Replace(tmp, target, null);
            }
            else
            {
                File.Move(tmp, target);
            }
            try
            {
                File.SetLastWriteTimeUtc(target, utcModified);
            }
            catch
            {
            }
        }

        public string LoadNotes(string tabName)
        {
            string path = GetNotePath(tabName);
            if (!File.Exists(path))
            {
                return string.Empty;
            }
            return File.ReadAllText(path, Encoding.UTF8);
        }

        public void SaveNotes(string tabName, string text)
        {
            File.WriteAllText(GetNotePath(tabName), text != null ? text : string.Empty, new UTF8Encoding(false));
        }

        private static readonly string[] ImageExtensions = new string[]
        {
            ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".tif", ".tiff"
        };

        private const long MaxPreviewImageBytes = 20L * 1024L * 1024L;

        public static bool IsImageExtension(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }
            string ext = Path.GetExtension(path);
            if (string.IsNullOrEmpty(ext))
            {
                return false;
            }
            foreach (string candidate in ImageExtensions)
            {
                if (string.Equals(ext, candidate, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        /* 从内存字节解码缩略图并冻结，避免占用 data\inbox 内的文件句柄 */
        public static ImageSource TryLoadImageThumbnail(string path, int decodeWidth)
        {
            try
            {
                FileInfo fi = new FileInfo(path);
                if (!fi.Exists || fi.Length <= 0 || fi.Length > MaxPreviewImageBytes)
                {
                    return null;
                }
                byte[] bytes = File.ReadAllBytes(fi.FullName);
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = decodeWidth;
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                }
            }
            catch
            {
                return null;
            }
        }

        public List<InboxEntry> LoadInboxEntries()
        {
            Directory.CreateDirectory(InboxDir);
            List<InboxEntry> list = new List<InboxEntry>();

            string[] dirs = Directory.GetDirectories(InboxDir);
            Array.Sort(dirs, delegate (string a, string b)
            {
                int cmp = Directory.GetLastWriteTimeUtc(b).CompareTo(Directory.GetLastWriteTimeUtc(a));
                return cmp != 0 ? cmp : string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            });
            foreach (string d in dirs)
            {
                DirectoryInfo di = new DirectoryInfo(d);
                if ((di.Attributes & FileAttributes.Hidden) != 0)
                {
                    continue;
                }
                InboxEntry entry = new InboxEntry();
                entry.Name = di.Name;
                entry.FullPath = di.FullName;
                entry.IsDirectory = true;
                entry.SizeText = "文件夹";
                entry.ModifiedText = di.LastWriteTime.ToString("MM-dd HH:mm");
                entry.Icon = NativeMethods.GetShellIcon(di.FullName, true);
                list.Add(entry);
            }

            string[] files = Directory.GetFiles(InboxDir);
            Array.Sort(files, delegate (string a, string b)
            {
                int cmp = File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a));
                return cmp != 0 ? cmp : string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            });
            foreach (string f in files)
            {
                FileInfo fi = new FileInfo(f);
                if ((fi.Attributes & FileAttributes.Hidden) != 0)
                {
                    continue;
                }
                InboxEntry entry = new InboxEntry();
                entry.Name = fi.Name;
                entry.FullPath = fi.FullName;
                entry.IsDirectory = false;
                entry.SizeText = FormatSize(fi.Length);
                entry.ModifiedText = fi.LastWriteTime.ToString("MM-dd HH:mm");
                entry.Icon = NativeMethods.GetShellIcon(fi.FullName, false);
                entry.IsImage = IsImageExtension(fi.FullName);
                if (entry.IsImage)
                {
                    entry.Thumbnail = TryLoadImageThumbnail(fi.FullName, 64);
                }
                list.Add(entry);
            }

            return list;
        }

        public string SavePngBytesToInbox(byte[] pngBytes)
        {
            Directory.CreateDirectory(InboxDir);
            string fileName = string.Format("图片_{0}.png", DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            string target = ResolveUniquePath(InboxDir, fileName, false);
            File.WriteAllBytes(target, pngBytes);
            return target;
        }

        public string SaveClipboardTextToInbox(string text)
        {
            Directory.CreateDirectory(InboxDir);
            string stem = ExtractSafeStemFromText(text);
            string fileName = !string.IsNullOrEmpty(stem)
                ? stem + ".txt"
                : string.Format("剪贴板_{0}.txt", DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            string target = ResolveUniquePath(InboxDir, fileName, false);
            File.WriteAllText(target, text, new UTF8Encoding(false));
            return target;
        }

        private static string ExtractSafeStemFromText(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }
            string[] lines = text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            char[] invalid = Path.GetInvalidFileNameChars();
            foreach (string rawLine in lines)
            {
                StringBuilder sb = new StringBuilder();
                bool prevSpace = false;
                foreach (char ch in rawLine.Trim())
                {
                    if (char.IsControl(ch) || Array.IndexOf(invalid, ch) >= 0)
                    {
                        continue;
                    }
                    if (char.IsWhiteSpace(ch))
                    {
                        if (!prevSpace && sb.Length > 0)
                        {
                            sb.Append(' ');
                            prevSpace = true;
                        }
                        continue;
                    }
                    sb.Append(ch);
                    prevSpace = false;
                    if (sb.Length >= 24)
                    {
                        break;
                    }
                }
                string candidate = sb.ToString().Trim().TrimEnd('.');
                if (!string.IsNullOrEmpty(candidate))
                {
                    return candidate;
                }
            }
            return string.Empty;
        }

        public bool IsDirectlyInInbox(string path)
        {
            string parent = Path.GetDirectoryName(Path.GetFullPath(path));
            string inboxFull = Path.GetFullPath(InboxDir).TrimEnd(Path.DirectorySeparatorChar);
            return parent != null && string.Equals(parent.TrimEnd(Path.DirectorySeparatorChar), inboxFull, StringComparison.OrdinalIgnoreCase);
        }

        /* 跨盘符移动/复制至 inbox\，重名时自动追加序号防止覆盖 */
        public string TransferIntoInbox(string sourcePath, bool move)
        {
            bool isDir = Directory.Exists(sourcePath);
            if (!isDir && !File.Exists(sourcePath))
            {
                return null;
            }
            if (IsDirectlyInInbox(sourcePath))
            {
                return null;
            }

            string fileName = Path.GetFileName(sourcePath.TrimEnd(Path.DirectorySeparatorChar));
            string targetPath = ResolveUniquePath(InboxDir, fileName, isDir);

            if (isDir)
            {
                if (move)
                {
                    FileSystem.MoveDirectory(sourcePath, targetPath, UIOption.OnlyErrorDialogs, UICancelOption.DoNothing);
                }
                else
                {
                    FileSystem.CopyDirectory(sourcePath, targetPath, UIOption.OnlyErrorDialogs, UICancelOption.DoNothing);
                }
                return targetPath;
            }

            if (move)
            {
                FileSystem.MoveFile(sourcePath, targetPath, UIOption.OnlyErrorDialogs, UICancelOption.DoNothing);
            }
            else
            {
                FileSystem.CopyFile(sourcePath, targetPath, UIOption.OnlyErrorDialogs, UICancelOption.DoNothing);
            }
            return targetPath;
        }

        public void SendToRecycleBin(InboxEntry entry)
        {
            if (entry.IsDirectory)
            {
                if (Directory.Exists(entry.FullPath))
                {
                    FileSystem.DeleteDirectory(entry.FullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                }
                return;
            }
            if (File.Exists(entry.FullPath))
            {
                FileSystem.DeleteFile(entry.FullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            }
        }

        public void LogError(Exception ex)
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                string line = string.Format("[{0}] {1}{2}", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), ex.ToString(), Environment.NewLine);
                File.AppendAllText(ErrorLogPath, line, new UTF8Encoding(false));
            }
            catch
            {
            }
        }

        private static string ResolveUniquePath(string dir, string name, bool isDir)
        {
            string candidate = Path.Combine(dir, name);
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
            {
                return candidate;
            }

            string stem = isDir ? name : Path.GetFileNameWithoutExtension(name);
            string ext = isDir ? string.Empty : Path.GetExtension(name);
            for (int i = 2; i < 10000; i++)
            {
                string next = Path.Combine(dir, string.Format("{0} ({1}){2}", stem, i, ext));
                if (!File.Exists(next) && !Directory.Exists(next))
                {
                    return next;
                }
            }
            return Path.Combine(dir, string.Format("{0}_{1}{2}", stem, Guid.NewGuid().ToString("N").Substring(0, 6), ext));
        }

        private static string FormatSize(long bytes)
        {
            if (bytes < 1024) return string.Format("{0} B", bytes);
            if (bytes < 1024 * 1024) return string.Format("{0:0.#} KB", bytes / 1024.0);
            if (bytes < 1024L * 1024L * 1024L) return string.Format("{0:0.#} MB", bytes / (1024.0 * 1024.0));
            return string.Format("{0:0.##} GB", bytes / (1024.0 * 1024.0 * 1024.0));
        }

        private static T LoadJson<T>(string path) where T : class
        {
            if (!File.Exists(path))
            {
                return null;
            }
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(T));
                    return ser.ReadObject(ms) as T;
                }
            }
            catch
            {
                return null;
            }
        }

        private static void SaveJson<T>(string path, T obj)
        {
            string tmpPath = path + ".tmp";
            using (MemoryStream ms = new MemoryStream())
            {
                DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(T));
                ser.WriteObject(ms, obj);
                File.WriteAllBytes(tmpPath, ms.ToArray());
            }
            if (File.Exists(path))
            {
                File.Replace(tmpPath, path, null);
                return;
            }
            File.Move(tmpPath, path);
        }
    }
}
