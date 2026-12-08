using System.Globalization;
using System.Windows;

namespace Rdr2ModManager.Services;

public static partial class Loc
{
    public static IReadOnlyList<(string Code, string Name, string Label)> Languages { get; } =
        Array.AsReadOnly(new[]
        {
            ("zh", "中文", "中文"),
            ("en", "English", "EN"),
            ("pt-BR", "Português (Brasil)", "PT-BR")
        });

    public static string Language { get; private set; } = "zh";
    public static string ListSeparator => Language == "zh" ? "、" : ", ";

    public static event Action? Changed;

    private static readonly Dictionary<string, string> En = new()
    {
        // ---- view model: titles, sidebar, empty states ----
        ["未分类"] = "Uncategorized",
        ["就绪"] = "Ready",
        ["未选择游戏目录"] = "No game folder",
        ["尚未选择 RDR2 游戏目录"] = "RDR2 game folder not selected",
        ["尚未选择游戏目录"] = "No game folder selected",
        ["点击“更改目录”，选择包含 RDR2.exe 的游戏根目录。"] = "Click \"Change folder\" and pick the game root containing RDR2.exe.",
        ["全部模组"] = "All mods",
        ["LML 模组"] = "LML mods",
        ["ASI 脚本"] = "ASI scripts",
        ["已禁用"] = "Disabled",
        ["模组看板"] = "Mod board",
        ["视图"] = "Views",
        ["自定义分类"] = "Categories",
        ["新建分类"] = "New category",
        ["保存更改"] = "Save changes",
        ["保存更改 •"] = "Save changes •",
        ["请选择游戏目录以扫描模组。"] = "Select a game folder to scan mods.",
        ["未发现模组"] = "No mods found",
        ["没有匹配的模组"] = "No matching mods",
        ["尝试清空搜索词，或切换到其他分类。"] = "Clear the search or switch to another category.",
        ["已选择 {0} 个模组"] = "{0} mods selected",
        ["可批量启用 / 禁用、加入分类或卸载。"] = "Enable, disable, categorize or uninstall them in bulk.",
        ["无附加说明"] = "No description",
        ["有点即可"] = "OK",

        // ---- status messages ----
        ["有未保存的更改，点击“保存更改”后才会写入游戏。"] = "Unsaved changes — click \"Save changes\" to apply them to the game.",
        ["可选组件已更改，保存后会同步部署到游戏目录。"] = "Optional components changed; they will be deployed on save.",
        ["已标记为启用，保存后生效。"] = "Marked as enabled — takes effect after saving.",
        ["已标记为禁用，保存后生效。"] = "Marked as disabled — takes effect after saving.",
        ["加载顺序已调整（仅 LML 模组），保存后写入 mods.xml。"] = "Load order changed (LML only) — written to mods.xml on save.",
        ["加载顺序已调整（拖拽，仅 LML 模组），保存后写入 mods.xml。"] = "Load order changed by dragging (LML only) — written to mods.xml on save.",
        ["已置顶，保存后生效。"] = "Moved to top — takes effect after saving.",
        ["已置底，保存后生效。"] = "Moved to bottom — takes effect after saving.",
        ["各分类栏内的 LML 已按名称重排，保存后生效。"] = "LML mods sorted by name in each column — takes effect after saving.",
        ["检查完成：已启用模组之间没有同名文件冲突。"] = "Check complete: no file name conflicts among enabled mods.",
        ["配置的模组目录不存在，已使用默认 lml 目录。"] = "Configured mods folder is missing — using the default lml folder.",
        ["配置的模组目录无效，已使用默认 lml 目录。"] = "Configured mods folder is invalid — using the default lml folder.",
        ["配置的模组目录不能是游戏根目录，已使用默认 lml 目录。"] =
            "The mods folder cannot be the game root — using the default lml folder.",
        ["模组目录无效"] = "Invalid mods folder",
        ["模组目录不能是游戏根目录，也不能是游戏根目录下的 lml 文件夹。\n请选择单独的模组库目录。"] =
            "The mods folder cannot be the game root, nor the lml folder inside the game root.\nChoose a separate mod library folder.",
        ["原模组目录已不存在，已回退到默认 lml 目录。"] = "Previous mods folder is gone — fell back to the default lml folder.",
        ["已恢复默认模组目录（游戏目录\\lml）。"] = "Restored the default mods folder (game folder\\lml).",
        ["难度"] = "Difficulty",
        ["已识别 {0} 个模组 · LML {1} · ASI {2}"] = "{0} mods detected · LML {1} · ASI {2}",
        ["已识别 {0} 个模组（LML {1} / ASI {2}）。"] = "{0} mods detected (LML {1} / ASI {2}).",
        ["已识别 {0} 个模组（LML {1} / ASI {2}）。保存时会同步部署到游戏目录。"] =
            "{0} mods detected (LML {1} / ASI {2}). Enabled mods will be deployed to the game on save.",
        ["{0}（另有 {1} 条提示）"] = "{0} (and {1} more notices)",
        ["已保存。已部署 {0} 个文件。"] = "Saved. Deployed {0} files.",
        ["已保存。已部署 {0} 个文件，回滚 {1} 个。"] = "Saved. Deployed {0} files, rolled back {1}.",
        ["已保存。"] = "Saved.",
        ["保存时发生 {0} 个错误，请检查文件是否被占用。"] = "{0} errors while saving — check whether files are in use.",
        ["LML  {0} / {1} 启用"] = "LML  {0} / {1} enabled",
        ["ASI  {0} / {1} 启用"] = "ASI  {0} / {1} enabled",

        // ---- dialogs ----
        ["按名称排序"] = "Sort by name",
        ["将按名称 A→Z 重新排列每个分类栏内 {0} 个 LML 模组的顺序。\n\n仅调整 LML 模组，ASI 脚本不受影响。"] =
            "This re-sorts {0} LML mods A→Z inside each column.\n\nASI scripts are not affected.",
        ["开始排序"] = "Sort",
        ["游戏正在运行"] = "Game is running",
        ["检测到 RDR2.exe 正在运行。LML 可能在游戏退出时重写 mods.xml，现在保存的内容可能被覆盖。\n\n仍要保存吗？"] =
            "RDR2.exe is running. LML may rewrite mods.xml when the game exits, overwriting what you save now.\n\nSave anyway?",
        ["仍然保存"] = "Save anyway",
        ["无法保存"] = "Cannot save",
        ["尚未选择有效的游戏目录。"] = "No valid game folder selected.",
        ["保存失败"] = "Save failed",
        ["出错了"] = "Something went wrong",
        ["提示"] = "Notice",
        ["确定"] = "OK",
        ["取消"] = "Cancel",
        ["已重新扫描模组，没有发现变化。"] = "Rescanned the mods folder — no changes.",
        ["已重新扫描：发现 {0} 个新模组（默认不勾选，标记为“新”）。"] =
            "Rescanned: {0} new mods found (left disabled and marked “new”).",
        ["已重新扫描：{0} 个模组已不在目录中。"] = "Rescanned: {0} mods are no longer in the folder.",
        ["检查模组冲突"] = "Check mod conflicts",
        ["同名文件通常由加载顺序靠后的模组覆盖；相关模组已在看板中标记。"] =
            "Files with the same name are normally overwritten by mods later in load order; affected mods are marked on the board.",
        ["发现 {0} 组文件冲突，相关模组已标记。"] = "{0} conflict groups found; affected mods are marked.",
        ["已启用模组之间共发现 {0} 组同名文件冲突：\n\n{1}{2}\n\n同名文件通常由加载顺序靠后的模组覆盖；相关模组已在看板中标记。"] =
            "{0} groups of same-name files were found among enabled mods:\n\n{1}{2}\n\nFiles with the same name are normally overwritten by mods later in load order; affected mods are marked on the board.",
        ["\n… 另有 {0} 组"] = "\n… and {0} more groups",
        ["缺少前置："] = "Missing requirements: ",
        ["与其他模组存在 {0} 组同名文件"] = "{0} same-name file groups with other mods",
        ["{0}（未安装）"] = "{0} (not installed)",
        ["{0}（已禁用）"] = "{0} (disabled)",
        ["已移动到分类“{0}”并调整加载顺序，保存后生效。"] = "Moved to \"{0}\" and re-ordered — takes effect after saving.",
        ["已移动到分类“{0}”。"] = "Moved to \"{0}\".",
        ["加载顺序已调整（仅 LML），保存后写入 mods.xml。"] = "Load order changed (LML only) — written to mods.xml on save.",

        // ---- uninstall flow ----
        ["卸载模组"] = "Uninstall mods",
        ["卸载 {0} 个模组？"] = "Uninstall {0} mods?",
        ["将执行以下操作：\n"] = "The following will happen:\n",
        ["· 启用中的 ASI 脚本会被移入 trash 目录\n"] = "· Enabled ASI scripts are moved to the trash folder\n",
        ["· 已部署到游戏目录的文件（含可选组件）会先自动回滚\n"] = "· Files deployed to the game (including optional components) are rolled back first\n",
        ["· LML 模组文件夹会整体移入 trash 目录\n"] = "· LML mod folders are moved into the trash folder\n",
        ["· 模组文件夹会整体移入 trash 目录\n"] = "· Mod folders are moved into the trash folder\n",
        ["（回收站可手动恢复）"] = "(you can restore them manually from the trash folder)",
        ["卸载"] = "Uninstall",
        ["已卸载 {0} 个模组，内容保存在 trash 目录。"] = "{0} mods uninstalled; contents are in the trash folder.",
        ["已卸载 {0} 个模组，并回滚 {1} 个部署文件，内容保存在 trash 目录。"] =
            "{0} mods uninstalled and {1} deployed files rolled back; contents are in the trash folder.",
        ["卸载时发生 {0} 个错误。"] = "{0} errors during uninstall.",
        ["卸载失败"] = "Uninstall failed",

        // ---- start game ----
        ["未找到启动程序"] = "Launcher not found",
        ["游戏目录中没有找到 Launcher.exe、RDR2.exe 或启动 bat。"] = "No Launcher.exe, RDR2.exe or start .bat found in the game folder.",
        ["已启动游戏。"] = "Game started.",
        ["启动游戏失败：{0}"] = "Failed to start the game: {0}",

        // ---- folders ----
        ["游戏目录"] = "Game folder",
        ["模组目录"] = "Mods folder",
        ["默认"] = "Default",
        ["自定义"] = "Custom",
        ["选择"] = "Browse",
        ["更改目录"] = "Change folder",
        ["打开目录"] = "Open folder",
        ["开始游戏"] = "Start game",
        ["已切换游戏目录：{0}"] = "Game folder changed: {0}",
        ["目录无效。"] = "Invalid folder.",
        ["未选择有效的游戏目录。"] = "No valid game folder selected.",
        ["已记住自定义目录。"] = "Custom folder saved.",
        ["选择模组目录"] = "Choose mods folder",
        ["请选择包含 lml/ASI 的模组根目录。"] = "Pick the mods root containing lml/ASI.",
        ["该目录无效。"] = "That folder is invalid.",
        ["目录已更改，重新扫描中…"] = "Folder changed, rescanning…",
        ["打开位置"] = "Open location",
        ["加入分类…"] = "Add to category…",
        ["移出分类"] = "Remove from categories",
        ["启用所选"] = "Enable selected",
        ["禁用所选"] = "Disable selected",
        ["刷新列表"] = "Refresh list",
        ["打开所在位置"] = "Open file location",
        ["卸载模组…"] = "Uninstall mods…",
        ["已启用"] = "Enabled",
        ["可选 {0}"] = "Optional {0}",
        ["冲突 {0}"] = "Conflict {0}",
        ["拖动中"] = "Dragging",
        ["切换到黑夜模式"] = "Switch to dark mode",
        ["切换到明亮模式"] = "Switch to light mode",

        // ---- deployment / scanning messages ----
        ["游戏目录不存在，无法部署。"] = "Game folder does not exist; cannot deploy.",
        ["文件冲突：{0} 同时来自 {1} 与其他模组，已保留先部署的副本。"] =
            "File conflict: {0} comes from {1} and another mod; the first deployed copy was kept.",
        ["{0}：读取目录 {1} 失败（{2}）"] = "{0}: failed to read folder {1} ({2})",
        ["{0} 同时存在于多个 lml 目录，已使用 {1} 中的副本。"] = "{0} exists in multiple lml folders; using the copy in {1}.",
        ["mods.xml 解析失败（{0}）：{1}"] = "Failed to parse mods.xml ({0}): {1}",
        ["写入 {0} 失败：{1}"] = "Failed to write {0}: {1}",
        ["{0}：模组文件夹已不存在"] = "{0}: mod folder no longer exists",
        ["{0}：脚本文件已不存在"] = "{0}: script file no longer exists",
        ["{0}：{1}"] = "{0}: {1}",
        ["部署 {0} 失败：{1}"] = "Failed to deploy {0}: {1}",
        ["回滚 {0} 失败：{1}"] = "Failed to roll back {0}: {1}",
        ["{0}：目标文件 {1} 已存在"] = "{0}: target file {1} already exists",
        ["{0}/install.xml 读取失败，已使用文件夹名。"] = "Failed to read {0}/install.xml; using the folder name.",

        // ---- view model: folder tips / empty states ----
        ["默认：游戏目录下的 lml 文件夹 + 游戏根目录 ASI"] = "Default: the lml folder inside the game folder + ASI in the game root",
        ["兼容游戏根 LML：{0}"] = "Also scanning root LML: {0}",
        ["兼容游戏根目录 ASI：{0}"] = "Also scanning root ASI: {0}",
        ["LML：{0}\n（递归识别子文件夹中的 lml）{1}\nASI：{2}\n（递归识别子文件夹中的 ASI）{3}"] =
            "LML: {0}\n(recursively scans lml folders in subfolders){1}\nASI: {2}\n(recursively scans ASI in subfolders){3}",
        ["LML 模组应放在模组目录或游戏 lml 中（每个模组含 install.xml）；ASI 脚本放在模组目录或游戏根目录。"] =
            "LML mods belong in the mods folder or the game's lml folder (each with install.xml); ASI scripts go in the mods folder or game root.",

        // ---- status messages ----
        ["已保存 mods.xml 与 ASI 状态。"] = "Saved mods.xml and ASI state.",
        [" 已重命名 {0} 个 ASI 文件。"] = " Renamed {0} ASI files.",
        [" 已部署 {0} 个文件。"] = " Deployed {0} files.",
        [" 已部署 {0} 个文件，回滚 {1} 个。"] = " Deployed {0} files, rolled back {1}.",
        [" 已备份：backups/{0}"] = " Backup: backups/{0}",
        [" 已备份 {0} 个 mods.xml"] = " Backed up {0} mods.xml files",
        ["已重新扫描模组。"] = "Rescanned mods.",
        ["游戏已启动。"] = "Game started.",
        ["启动失败"] = "Launch failed",
        ["模组目录：{0}"] = "Mods folder: {0}",
        ["已卸载 {0} 个，{1} 个未能卸载。"] = "Uninstalled {0}, {1} failed.",
        ["已卸载 {0} 个模组（已移至 trash，可手动恢复）。"] = "Uninstalled {0} mods (moved to trash; restore manually if needed).",
        ["已卸载 {0} 个模组，并回滚 {1} 个部署文件（已移至 trash，可手动恢复）。"] =
            "Uninstalled {0} mods and rolled back {1} deployed files (moved to trash; restore manually if needed).",
        ["部分模组未能卸载"] = "Some mods could not be uninstalled",
        ["已将所选模组移出所有分类。"] = "Removed the selected mods from all categories.",
        ["已将 {0} 个模组加入分类“{1}”。"] = "Added {0} mods to \"{1}\".",
        ["已创建分类“{0}”。把模组拖到新栏，或右键 → 加入分类… 即可归类。"] =
            "Created \"{0}\". Drag mods into the new column, or right-click → Add to category…",
        ["确定卸载 {0} 个模组吗？\n\n· LML 模组：整个模组文件夹会被移动\n· ASI 脚本：脚本文件及同名 .ini 会被移动\n· LML+ASI 混合模组：LML 文件夹与关联 ASI 会一起移动\n· 已部署到游戏目录的文件（含可选组件）会先自动回滚\n\n文件不会永久删除，而是移动到：\n{1}\n\n需要时可从该目录手动恢复。"] =
            "Uninstall {0} mods?\n\n· LML mods: the whole mod folder is moved\n· ASI scripts: the script file and same-name .ini are moved\n· LML+ASI mixed mods: the LML folder and its linked ASI move together\n· Files deployed to the game (including optional components) are rolled back first\n\nNothing is permanently deleted; items move to:\n{1}\n\nYou can restore them manually from that folder.",

        // ---- dialogs ----
        ["有未保存的更改"] = "Unsaved changes",
        ["启动游戏前是否保存当前勾选与加载顺序？"] = "Save your current selections and load order before launching?",
        ["保存并启动"] = "Save and launch",
        ["直接启动"] = "Launch without saving",
        ["退出 RDR2 Mod Manager"] = "Exit RDR2 Mod Manager",
        ["当前有未保存的勾选 / 排序更改。"] = "There are unsaved selection / order changes.",
        ["保存并退出"] = "Save and exit",
        ["直接退出"] = "Exit without saving",
        ["刷新会丢弃尚未保存的勾选与排序更改，是否继续？"] = "Refreshing discards unsaved selection and order changes. Continue?",
        ["刷新"] = "Refresh",
        ["选择 Red Dead Redemption 2 游戏根目录"] = "Select the Red Dead Redemption 2 game root",
        ["目录可能不正确"] = "Folder may be incorrect",
        ["在所选目录中没有找到 RDR2.exe 或 lml 文件夹。\n仍要使用这个目录吗？"] =
            "No RDR2.exe or lml folder was found in the selected folder.\nUse it anyway?",
        ["仍然使用"] = "Use anyway",
        ["选择 LML 模组目录"] = "Select the LML mods folder",
        ["目录无效"] = "Invalid folder",
        ["目录不存在"] = "Folder does not exist",
        ["切换模组目录"] = "Switch mods folder",
        ["切换模组目录会丢弃尚未保存的勾选与排序更改，是否继续？"] =
            "Switching the mods folder discards unsaved selection and order changes. Continue?",
        ["切换"] = "Switch",
        ["目录中没有模组"] = "No mods in folder",
        ["该目录下没有发现 lml 文件夹、LML 模组（install.xml）或 ASI 脚本。\n仍要将它设为模组根目录吗？"] =
            "No lml folder, LML mod (install.xml) or ASI script was found there.\nSet it as the mods root anyway?",
        ["恢复默认模组目录"] = "Restore default mods folder",
        ["恢复默认"] = "Restore default",
        ["无法打开目录"] = "Cannot open folder",
        ["无法打开位置"] = "Cannot open location",

        // ---- categories ----
        ["新建分类…"] = "New category…",
        ["重命名分类"] = "Rename category",
        ["重命名分类…"] = "Rename category…",
        ["输入新的分类名称："] = "Enter the new category name:",
        ["输入分类名称（例如：画质、玩法、必备前置）"] = "Enter a category name (e.g. Graphics, Gameplay, Requirements)",
        ["分类名称不能为空。"] = "The category name cannot be empty.",
        ["已存在同名分类。"] = "A category with that name already exists.",
        ["删除分类"] = "Delete category",
        ["删除分类…"] = "Delete category…",
        ["删除"] = "Delete",
        ["确定删除分类“{0}”吗？\n\n模组本身不会被删除，只会回到“未分类”。"] =
            "Delete category \"{0}\"?\n\nMods themselves are not deleted; they return to Uncategorized.",
        ["分类已重命名为“{0}”。"] = "Category renamed to \"{0}\".",
        ["分类已删除，相关模组已回到未分类。"] = "Category deleted; its mods returned to Uncategorized.",
        ["分类“{0}”已{1}，加载顺序相应调整，保存后生效。"] = "Category \"{0}\" moved {1}; load order updated — takes effect after saving.",
        ["分类“{0}”位置已调整，右侧分类的模组排在其后，保存后生效。"] =
            "Category \"{0}\" moved; mods in categories to its right now follow it — takes effect after saving.",
        ["左移"] = "left",
        ["右移"] = "right",

        // ---- prerequisites & async save ----
        ["正在保存…"] = "Saving…",
        ["正在保存并部署到游戏目录…"] = "Saving and deploying to the game folder…",
        ["保存失败：{0}"] = "Save failed: {0}",
        ["设置前置依赖…"] = "Edit prerequisites…",
        ["设置前置依赖"] = "Prerequisites",
        ["选择启用“{0}”前必须先启用的模组："] =
            "Select the mods that must be enabled before \"{0}\" can be enabled:",
        ["没有其他模组可作为前置。"] = "No other mods are available as prerequisites.",
        ["已清除“{0}”的前置依赖。"] = "Cleared prerequisites for \"{0}\".",
        ["已设置“{0}”的前置依赖。"] = "Updated prerequisites for \"{0}\".",

        // ---- mod profiles ----
        ["保存当前勾选为模组包…"] = "Save current selection as a mod pack…",
        ["（还没有模组包）"] = "(no mod packs yet)",
        ["{0}（{1} 个模组）"] = "{0} ({1} mods)",
        ["应用此模组包"] = "Apply this mod pack",
        ["用当前勾选覆盖"] = "Overwrite with current selection",
        ["重命名…"] = "Rename…",
        ["删除…"] = "Delete…",
        ["新建模组包"] = "New mod pack",
        ["输入模组包名称（保存当前的勾选组合，之后可一键恢复）："] =
            "Enter a mod pack name (saves the current selection so you can restore it later):",
        ["模组包名称不能为空。"] = "The mod pack name cannot be empty.",
        ["已存在同名模组包。"] = "A mod pack with that name already exists.",
        ["当前没有勾选任何模组，仍要保存这个空模组包吗？"] =
            "No mods are checked right now. Save this empty mod pack anyway?",
        ["已保存模组包“{0}”（{1} 个模组）。"] = "Saved mod pack \"{0}\" ({1} mods).",
        ["已应用模组包“{0}”（启用 {1} 个模组），点击“保存更改”后写入游戏。"] =
            "Applied mod pack \"{0}\" ({1} mods enabled). Click \"Save changes\" to write it to the game.",
        ["覆盖模组包"] = "Overwrite mod pack",
        ["用当前勾选覆盖模组包“{0}”吗？"] = "Overwrite mod pack \"{0}\" with the current selection?",
        ["覆盖"] = "Overwrite",
        ["已用当前勾选更新模组包“{0}”（{1} 个模组）。"] =
            "Updated mod pack \"{0}\" from the current selection ({1} mods).",
        ["重命名模组包"] = "Rename mod pack",
        ["输入新的模组包名称："] = "Enter the new mod pack name:",
        ["模组包已重命名为“{0}”。"] = "Mod pack renamed to \"{0}\".",
        ["删除模组包"] = "Delete mod pack",
        ["删除模组包“{0}”吗？模组本身不会受影响。"] =
            "Delete mod pack \"{0}\"? The mods themselves are not affected.",
        ["已删除模组包“{0}”。"] = "Deleted mod pack \"{0}\".",

        // ---- category colors ----
        ["分类颜色"] = "Category color",
        ["无颜色（默认）"] = "No color (default)",
        ["红色"] = "Red",
        ["橙色"] = "Orange",
        ["琥珀"] = "Amber",
        ["绿色"] = "Green",
        ["青色"] = "Teal",
        ["蓝色"] = "Blue",
        ["靛蓝"] = "Indigo",
        ["紫色"] = "Purple",
        ["粉色"] = "Pink",
        ["棕色"] = "Brown",
        ["灰色"] = "Gray",
        ["已恢复“{0}”的默认颜色。"] = "Restored the default color for \"{0}\".",
        ["已把“{0}”设为{1}。"] = "Set the color of \"{0}\" to {1}.",

        // ---- additional display labels and scan notices ----
        ["LML 模组 {0}"] = "LML mod {0}",
        ["游戏 lml"] = "Game lml",
        ["游戏根目录"] = "Game root",
        ["发现重复脚本 {0}，已忽略旧的禁用副本。"] = "Duplicate script {0}: ignored the old disabled copy.",
        ["发现重复脚本：{0}"] = "Duplicate script: {0}",
        ["发现重复脚本 {0}，已忽略：{1}"] = "Duplicate script {0}: ignored {1}",
        ["mods.xml 的加载顺序与看板分类布局不一致，已按看板重排；点击“保存更改”后写入。"] = "The load order in mods.xml differed from the board and was reordered to match. Click “Save changes” to write it to disk.",
        ["<时间戳>"] = "<timestamp>",
        ["全"] = "A",
        ["禁"] = "D",
        ["未"] = "U",
        ["分"] = "C",
    };

    public static string T(string zh)
    {
        if (Language == "pt-BR" && PtBr.TryGetValue(zh, out var pt))
            return pt;
        return Language != "zh" && En.TryGetValue(zh, out var en) ? en : zh;
    }

    public static string F(string zh, params object?[] args)
    {
        var template = T(zh);
        try { return string.Format(CultureInfo.CurrentCulture, template, args); }
        catch (FormatException) { return zh; }
    }

    public static void Apply(string? language)
    {
        Language = Languages.FirstOrDefault(option =>
            string.Equals(option.Code, language, StringComparison.OrdinalIgnoreCase)).Code ?? "zh";
        var app = Application.Current;
        if (app == null) return;

        var dict = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/Localization/Strings.{Language}.xaml", UriKind.Absolute)
        };

        var merged = app.Resources.MergedDictionaries;
        ResourceDictionary? old = null;
        foreach (var entry in merged)
        {
            var source = entry.Source?.OriginalString ?? "";
            if (source.Contains("/Localization/Strings.", StringComparison.OrdinalIgnoreCase))
            {
                old = entry;
                break;
            }
        }
        if (old != null) merged.Remove(old);
        merged.Add(dict);
        Changed?.Invoke();
    }

    public static void SetLanguage(string language)
    {
        if (string.Equals(Language, language, StringComparison.OrdinalIgnoreCase)) return;
        Apply(language);
        var config = ConfigService.Load();
        config.Language = Language;
        ConfigService.Save(config);
    }
}
