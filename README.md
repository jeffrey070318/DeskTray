# JustFrame-DeskTray

轻量级 Windows 11 桌面透明毛玻璃工作台，零第三方依赖，基于系统内置 `.NET Framework 4.8`（WPF + Win32 Acrylic）编译为单个可执行文件。

## 功能

- **双模式窗口**：默认贴壁纸常驻（不占任务栏、`Win+D` 不隐藏）；按 `Alt + Q` 呼出置顶并聚焦输入框，再按 `Alt + Q` 或 `Esc` 退回壁纸层。
- **待办（Todo）**：位于左栏，支持回车新增、勾选完成、置顶、双击编辑、右键删除与一键清理已完成；按「DDL」（有截止日期，上方，自动显示「M.d 剩X天 / M.d 今天 / M.d 超期X天」并按截止日排序）与「RightNow」（无截止日期，下方，按最新添加置顶）上下分块显示，跨零点自动刷新。
- **思路速记（Notes）**：位于右栏上方，纯文本多行编辑，右上角提供 `学业` / `RM` / `其他` 滑动切换（支持点击与滚轮切换），分别对应 `data\学业.md`、`data\RM.md`、`data\其他.md`，切换前立即保存，停笔 500ms 自动落盘。
- **待处理文件（Inbox）**：位于右栏下方，实时映射 `data\inbox\` 目录，按修改时间倒序显示；支持拖入文件/文件夹，或点击「粘贴」/ 按 `Ctrl+V` 直接粘贴剪贴板中的文件、截图图片（PNG 存盘、显示缩略图与悬停预览）及轻量文本片段（自动保存为 `.txt`）；默认拖入移动、按住 `Ctrl` 反转，粘贴始终复制，支持双击打开、复制文件/图片内容、定位文件、复制路径与移至回收站。
- **外观与托盘**：默认 `598×560` 左右两栏 2×2 布局（中线与两侧上下分隔条均可自由拖拽调比例并自动记忆）；无模糊纯透明底板（`11%` 渐变轻透，支持 `0%`–`85%` 实时微调）配**液态玻璃胶囊**文字衬底（斜向高光渐变、1px 折射反光描边、顶部高光细线、极简 5px 滚动条、空思路智能隐藏底框），搭配暖米色液态玻璃与深咖墨色字体（`#2D221A`、`PerMonitorV2` 高分屏锐利渲染）、自绘液态玻璃日历弹窗与右键菜单/提示框、锁定位置、四边缩放及系统托盘开机自启。

## 快捷键与操作

| 操作 | 行为 |
| :--- | :--- |
| `Alt + Q` | 切换置顶呼出 / 贴回壁纸层 |
| `Esc`（置顶模式） | 退回壁纸层 |
| 待办输入框 `Enter` | 新增待办（末尾支持 `@3d` / `@1/15` / `@2027-01-15` 快速指定截止日期） |
| 点击待办右侧 `日期` / 倒计时标签 | 弹出日期选择器快速设置或修改截止日期 |
| `Ctrl + V` / 点击「粘贴」 | 粘贴剪贴板文件、截图图片或轻量文档至 `data\inbox\`（文本框聚焦时仅拦截纯文件/图片） |
| 拖入文件 + `Ctrl` | 临时反转当前默认模式（移动 ↔ 复制） |
| 双击待办项 | 行内编辑（`Enter` 保存，`Esc` 取消） |
| 双击文件项 | 使用系统默认程序打开 |

## 构建与运行

需要 Windows 11 与系统自带 `.NET Framework 4.8`（无需安装额外 SDK）。

```powershell
.\build.ps1
.\JustFrame-DeskTray.exe
```

## 数据目录

运行后自动在程序同级生成 `data/`（已被 `.gitignore` 忽略，不随仓库提交）：

| 路径 | 用途 |
| :--- | :--- |
| `data\config.json` | 窗口位置、尺寸、透明度、分栏比例与默认拖放模式 |
| `data\todos.json` | 待办事项数据 |
| `data\学业.md` / `RM.md` / `其他.md` | 思路速记三个分类对应的 Markdown 文件（首次升级保留原 `notes.md` 并迁入 `其他.md`） |
| `data\inbox\` | 待处理文件真实暂存目录 |
| `data\sync_state.json` | 云端双向同步哈希与版本状态（自动生成） |

## 云端同步与移动端 PWA

`cloud/` 目录包含基于 **Cloudflare Workers + D1 + Static Assets** 的同步接口与移动端液态玻璃 PWA（免费额度内零费用、无需绑卡）：

- 手机端：`https://tray.justframe.dev`（浏览器「安装应用 / 添加到主屏幕」即可独立全屏使用）
- 同步接口：`https://api.justframe.dev`（需 Bearer Token 鉴权，口令仅存于 Worker Secret 与本地 `data\config.json`）
- 桌面端在 `data\config.json` 配置 `SyncEnabled: true`、`SyncUrl` 与 `SyncToken` 后自动启用后台增量同步（每 30s 及改动 1.5s 后触发）。
- 轻量文件上限：单文件 `≤ 2 MB`（手机拍照超 `1.6 MB` 自动压缩为 JPEG 上传）。

```powershell
cd cloud
npm install
npx wrangler login
npx wrangler d1 execute justframe-tray-db --remote --file=./schema.sql
npx wrangler secret put SYNC_TOKEN
npx wrangler deploy
```

## 安卓桌面小组件（APK）

`android/` 提供极简原生 Android 客户端与液态玻璃桌面待办卡片（`4×3` 可缩放、可调透明度、支持卡片内直接勾选完成 `DDL` / `RightNow` 待办，点击标题打开内嵌 `tray.justframe.dev` 主界面）。

- GitHub Actions（`.github/workflows/android-apk.yml`）在每次 `android/` 变更时自动云端构建并更新 Release `android-latest` 中的 `JustFrame-Android.apk`：
  `https://github.com/jeffrey070318/JustFrame-DeskTray/releases/tag/android-latest`
- 安装后长按桌面添加「JustFrame 待办卡片」，填入 `SYNC_TOKEN` 并调节底板不透明度即可使用。
