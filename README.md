# RDR2 Mod Manager

简体中文 | [English](README.en.md)

![platform](https://img.shields.io/badge/platform-Windows%2010%2F11-0078D6)
![.NET](https://img.shields.io/badge/.NET-10-512BD4)

一个面向《Red Dead Redemption 2》的轻量模组管理器，支持 LML 与 ASI 模组。用分类看板管理模组，看板的排列顺序就是 LML 的加载顺序；保存时自动写入 `mods.xml`、切换 ASI 状态，并把自定义模组库中的内容部署到游戏目录。

单文件免安装 exe，自带 .NET 运行时，不修改游戏本体文件以外的任何东西。

![界面截图](imgs/screenshot.png)

## 功能特性

- **分类看板**：每个分类是一列，可拖拽模组换栏/换序，也可拖拽整列调整分类顺序；分类支持自定义颜色、重命名、删除（删除后其中的模组自动回到「未分类」）。
- **加载顺序即看板顺序**：从左到右、从上到下决定 LML 加载顺序，保存时写入 `mods.xml`。顺序会记录在管理器配置里，重启后与保存时完全一致。
- **自动备份与回滚**：改写 `mods.xml`、覆盖游戏内已有文件之前自动备份到 `backups/`；禁用或卸载模组时自动撤回已部署的文件。
- **自定义模组库**：可以把模组目录指向游戏外的独立库（例如 `F:\Games\ModLibrary`），启用后由管理器把模组部署进游戏的 `lml` 目录，游戏本体保持干净。
- **ASI 管理**：识别游戏根目录与 ASI 目录下的 `.asi`，通过重命名 `.asi` / `.asi.disabled` 启用或禁用；一个模组文件夹里同时含 LML 与 ASI 时合并为一条「LML+ASI」记录，一个勾选框统一开关。
- **模组包（Profiles）**：保存当前勾选状态为一个模组包，随时一键切换、覆盖、重命名或删除；模组本身不受影响。
- **前置依赖检查**：自动识别模组目录里的命名空间依赖（例如 PNA 的 `-1907-` 目录对应「Project New Austin: 1907」），也可手动标注前置；前置缺失或未启用时，看板中对应模组整行变红并显示缺失项，避免进游戏才发现问题。
- **可选组件**：模组内含可选部分时（如画质选项、兼容补丁），在详情面板中逐项勾选，选择结果会保存。
- **冲突检测**：检查已启用模组之间是否有相同路径的文件，面板上直接显示冲突数量，点「检查冲突」可查看冲突分组。
- **查找与排序**：按名称、作者或文件夹搜索；支持按名称 A–Z 重排当前分类。
- **深浅主题 / 中外双语**：深色、明亮主题一键切换；界面支持简体中文与 English。
- **安全卸载**：卸载模组时内容移动到 exe 旁的 `trash/` 目录，不会直接删除；连同已部署文件一起撤回。

## 工作原理

1. **扫描**：读取游戏目录（含 `RDR2.exe`）、游戏 `lml` 目录，以及可选的独立模组库。一个含 `lml/install.xml` 的文件夹被视为一个 LML 模组，`.asi` 文件视为 ASI 模组。
2. **排列**：模组在分类看板中的位置决定顺序。分类信息只保存在管理器配置中，不会写进游戏文件。
3. **保存**：按看板顺序归一化后，把 LML 模组顺序写入 `lml/mods.xml`（写入失败则报错并终止）；按勾选状态重命名 ASI；把启用中的自定义库模组复制到游戏 `lml/<模组名>/`，并记录到 `deploy_manifest.json` 供后续回滚。
4. **保护**：每次覆盖前备份原始 `mods.xml` 与目标文件；检测到游戏正在运行时会提示先退出游戏，避免 LML 在退出时重写 `mods.xml` 覆盖刚保存的内容。

## 快速开始

1. 从 Releases 下载 `RDR2 Mod Manager.exe`（单文件，自包含运行时），放到任意文件夹运行；也可以放在游戏目录之外的管理器专用目录。
2. 选择**游戏目录**（包含 `RDR2.exe` 的目录）。程序会自动尝试寻找已安装的游戏。
3. 选择**模组目录**：
   - 默认使用游戏目录下的 `lml`；
   - 也可以选择独立的模组库文件夹，便于集中管理、跨存档复用。
   - 为保证安全，模组目录不能是游戏根目录，也不能是游戏根目录下的 `lml` 文件夹。
4. 在「模组看板」中勾选启用、拖拽分类与排序。
5. 点击「保存更改」。看到「已保存 mods.xml 与 ASI 状态」即生效，进入游戏即可。

> 前提：游戏已安装 Lenny's Mod Loader（LML），使用 ASI 模组时还需要 ASI 加载器（如 ScriptHookRDR2 / dinput8）。本工具只负责管理模组，不包含、也不安装这些依赖。

## 数据与安全

所有管理器数据都保存在 exe 旁边，方便整体备份或迁移：

| 文件 / 目录 | 作用 |
| --- | --- |
| `manager_config.json` | 目录设置、分类、模组包、排序、主题与语言等 |
| `backups/` | 覆盖前的 `mods.xml` 与部署文件备份 |
| `deploy_manifest.json` | 记录部署到游戏目录的文件，用于禁用/卸载时回滚 |
| `trash/` | 卸载模组的暂存目录，可手动清理 |

- 不会删除你的模组源文件；卸载只是移动到 `trash/`。
- 修改游戏内文件前会先备份，可随时从 `backups/` 还原。
- 保存前建议退出游戏；若游戏正在运行，程序会二次确认。

## 从源码构建

环境要求：Windows 10/11 x64、[.NET 10 SDK](https://dotnet.microsoft.com/download)。

```bash
# 普通构建
dotnet build -c Release

# 打包为单文件、自包含 exe（推荐）
dotnet publish Rdr2ModManager.csproj -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true \
  -o out
```

输出为 `out/Rdr2ModManager.exe`，重命名后可独立分发。仓库中的 `rdr2-mod-manager/scripts/publish.sh` 是一键发布脚本，会把产物直接覆盖到项目根目录的 `RDR2 Mod Manager.exe`。

## 项目结构

```
Rdr2ModManager.csproj        项目文件（WPF / net10.0-windows）
App.xaml(.cs)                应用入口与主题初始化
MainWindow.xaml(.cs)         主界面、看板、拖拽与右键菜单
Theme.xaml                   深浅两套主题资源
DialogWindow.*               统一风格的对话框
PrerequisitePickerWindow.cs  前置依赖选择器
Models/                      数据模型（模组、分类、配置）
ViewModels/                  主视图模型与命令
Services/
  GameModService.cs          扫描、保存 mods.xml、ASI 开关、冲突检测
  DeploymentService.cs       自定义模组库部署、备份与回滚
  ConfigService.cs           配置读写（exe 旁的 manager_config.json）
  ThemeService.cs            主题切换
  Localization.cs            中英文本
Localization/                Strings.zh.xaml / Strings.en.xaml
Assets/app.ico               应用图标
imgs/screenshot.png          README 截图
rdr2-mod-manager/            开发用技能文档（架构、UI 测试、发布脚本）
```

## 常见问题

**识别不到模组？**
确认游戏目录里有 `RDR2.exe`；LML 模组应位于 `<模组目录>/<模组名>/lml/install.xml`；ASI 模组放在游戏根目录或 ASI 目录。游戏自带的 `lml` 内容与自定义库都会被扫描。

**点了保存，游戏里却没变化？**
确认游戏已安装 Lenny's Mod Loader，ASI 模组需要 ASI 加载器；保存后重新启动游戏。个别模组需要额外的 ScriptHook 或前置，请查看模组说明。

**保存后关闭窗口，仍提示未保存？**
看板顺序一改变就会视为「未保存」。点「保存更改」成功后圆点消失，此时关闭不会再提示。

**模组卸载后去哪了？**
在 exe 旁的 `trash/` 目录中，按时间戳分文件夹保存，确认无误后可自行删除。

**换电脑或重装系统？**
复制 exe 与 `manager_config.json` 即可延续配置；如需保留备份与回滚记录，一并复制 `backups/` 和 `deploy_manifest.json`。

**为什么不能把模组目录选成游戏根目录？**
防止误把整个游戏目录当作模组库扫描、部署或卸载。请选择单独的模组库文件夹，或使用默认的游戏 `lml`。

## 免责声明

本项目是非官方工具，与 Rockstar Games、Take-Two Interactive 及 Lenny's Mod Loader 的开发者无关。仓库不包含任何游戏文件或模组文件。使用本工具需要你合法拥有《Red Dead Redemption 2》。模组的使用与版权遵循各自作者的规定，因使用模组造成的存档或游戏问题请自行评估风险。

## 许可证

本项目采用 [MIT 许可证](LICENSE)，可自由使用、修改与分发（包括商用），保留版权声明即可。

## 致谢

感谢 Lenny's Mod Loader、ScriptHookRDR2 以及 RDR2 模组社区的所有作者，让这个游戏拥有如此丰富的扩展。
