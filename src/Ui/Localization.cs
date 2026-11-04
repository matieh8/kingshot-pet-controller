namespace Kingshot.Ui;

/// <summary>
/// UI strings. English is the key; <see cref="T"/> returns the Chinese text when the language is
/// "zh". Keeping English as the key means every label in the code stays readable, and a missing
/// translation falls back to English instead of a placeholder.
/// </summary>
public static class L
{
    public static string Language { get; set; } = "en";
    public static bool Chinese => Language == "zh";

    public static string T(string english) => Chinese && Zh.TryGetValue(english, out var text) ? text : english;

    public static readonly string[] StatNamesZh = { "步兵杀伤力", "步兵生命值", "骑兵杀伤力", "骑兵生命值", "弓兵杀伤力", "弓兵生命值" };
    public static readonly string[] LevelNamesZh = { "灰", "绿", "蓝", "紫", "橙", "红", "满" };

    public static string Stat(int row) => Chinese ? StatNamesZh[row] : RunState.StatNames[row];
    public static string Stat(string english) { var row = Array.IndexOf(RunState.StatNames, english); return row >= 0 ? Stat(row) : english; }
    public static string Level(int level) => level < 0 ? "—" : Chinese ? LevelNamesZh[level] : RunState.LevelNames[level];

    static readonly Dictionary<string, string> Zh = new()
    {
        // Sidebar
        ["Run"] = "运行", ["Plan"] = "计划", ["History"] = "历史", ["Diagnostics"] = "诊断", ["Settings"] = "设置", ["Help"] = "帮助",
        ["How the modes work and what each setting means."] = "各模式的工作方式和每项设置的含义。",
        ["Open setup guide"] = "打开安装指南", ["GUIDE"] = "说明",
        ["The setup guide is a step-by-step page for a new PC: emulator, resolution, install, first run."] = "安装指南是面向新电脑的分步说明：模拟器、分辨率、安装、首次运行。",
        ["Setup Guide.html was not found next to the app."] = "未在程序旁找到 Setup Guide.html。",
        ["Pet Controller"] = "宠物控制器", ["EMULATOR"] = "模拟器", ["OCR on"] = "OCR 开", ["OCR off"] = "OCR 关",
        ["Idle"] = "空闲", ["Running"] = "运行中", ["Paused"] = "已暂停",
        // Run page
        ["Ready"] = "就绪", ["Press Start, or probe the screen from Diagnostics first."] = "点击“开始”，或先在“诊断”页探测屏幕。",
        ["Start"] = "开始", ["Pause"] = "暂停", ["Resume"] = "继续", ["Stop after step"] = "完成当前步骤后停止",
        ["IDLE"] = "空闲", ["RUNNING"] = "运行中", ["PAUSED"] = "已暂停", ["Probe"] = "探测",
        ["Stones left"] = "剩余精炼石", ["Used this run"] = "本次已用", ["Rate"] = "速率", ["Progress"] = "进度", ["ETA"] = "预计剩余",
        ["not read yet"] = "尚未读取", ["read from screen"] = "从屏幕读取", ["taps sent"] = "已点击次数",
        ["warming up"] = "统计中", ["stat slots at target"] = "达标属性数", ["at current rate"] = "按当前速率",
        ["Current pet"] = "当前宠物", ["Pet {0} of {1}"] = "宠物 {0} / {1}", ["cap {0}%"] = "上限 {0}%",
        ["refining {0}"] = "正在精炼 {0}", ["attempt {0}"] = "第 {0} 次", ["Chain"] = "宠物链", ["Chain · {0} pets"] = "宠物链 · {0} 只",
        ["phase {0} of {1}"] = "阶段 {0} / {1}", ["Avg / stat"] = "平均/属性", ["{0} stats done"] = "已完成 {0} 项", ["This pet"] = "当前宠物",
        ["stones"] = "精炼石", ["Floor"] = "下限", ["off"] = "关", ["stop below"] = "低于则停止",
        ["Activity"] = "活动日志", ["All"] = "全部", ["Stones"] = "精炼石", ["Milestones"] = "里程碑", ["Warnings"] = "警告",
        ["{0} warning"] = "{0} 条警告", ["{0} warnings"] = "{0} 条警告", ["Open log file"] = "打开日志文件",
        ["Last rolls"] = "最近结果", ["{0}% positive of {1}"] = "{1} 次中 {0}% 为正", ["counter says ~{0}"] = "计数器约 {0}",
        ["last {0} min: {1}/h"] = "最近 {0} 分钟：{1}/小时", ["Stone · {0}"] = "精炼石 · {0}", ["Retry"] = "重试", ["Replace"] = "替换",
        ["Stone counter: {0} left"] = "精炼石计数：剩余 {0}", [", {0} used this run"] = "，本次已用 {0}",
        ["{0} attempt {1}: stat {2}, overall {3}"] = "{0} 第 {1} 次：属性 {2}，总体 {3}",
        ["{0} reached {1} after {2} attempts."] = "{0} 在 {2} 次后达到 {1}。",
        ["Positive"] = "正", ["Negative"] = "负", ["Unknown"] = "未知",
        ["Paused at a safe point."] = "已在安全点暂停。", ["Resumed."] = "已继续。",
        ["Stop requested; the controller finishes its current step first."] = "已请求停止；控制器将先完成当前步骤。",
        ["Stopping after the current step…"] = "完成当前步骤后停止…", ["Controller exited with code {0}."] = "控制器已退出，代码 {0}。",
        ["Plan saved."] = "计划已保存。", ["Settings saved."] = "设置已保存。",
        ["KingshotPetController.exe was not found next to the UI."] = "未在界面程序旁找到 KingshotPetController.exe。",
        ["Could not start the controller"] = "无法启动控制器",
        ["Kingshot Pet Controller"] = "Kingshot 宠物控制器",
        // Plan page
        ["What the next run will do. Settings are saved when you press Start."] = "下一次运行的内容。点击“开始”时自动保存。",
        ["WORKFLOW"] = "工作流程", ["Mode"] = "模式", ["Pets in chain"] = "宠物数量", ["Priority stops at"] = "优先属性目标",
        ["Overall stops at"] = "总体目标", ["Stone floor (0 = off)"] = "精炼石下限（0 = 关）",
        ["Confirm MAX and read the stone counter with OCR"] = "用 OCR 确认满级并读取精炼石数量",
        ["Show the live emulator frame with detection boxes"] = "显示带检测框的模拟器实时画面",
        ["PRIORITY ORDER"] = "优先顺序", ["Move up"] = "上移", ["Move down"] = "下移", ["Save plan"] = "保存计划",
        ["Promote mode: items 1–3 are phase 1, items 4–6 are phase 2."] = "提升模式：第 1–3 项为阶段 1，第 4–6 项为阶段 2。",
        ["Priority mode"] = "优先模式", ["Auto chain"] = "自动链", ["Auto chain + promote priority"] = "自动链 + 优先提升",
        ["Auto chain + promote 3 stats"] = "自动链 + 提升 3 项属性",
        ["Refines the six stats in priority order on the current pet until each reaches the priority color."] = "在当前宠物上按优先顺序精炼六项属性，直到各项达到优先目标颜色。",
        ["Overall refinement to the overall color, then priority refinement to the priority color, on every pet in the chain."] = "对链中每只宠物：先总体精炼到总体目标颜色，再按优先顺序精炼到优先目标颜色。",
        ["Phase 1: the first three priority stats to the priority color on every pet. Phase 2: back to pet 1 for the remaining three."] = "阶段 1：每只宠物的前三项优先属性精炼到目标颜色。阶段 2：回到第 1 只宠物，精炼其余三项。",
        ["Chain over every pet refining only Infantry Health, Archer Lethality and Cavalry Lethality to the priority color."] = "遍历每只宠物，仅精炼步兵生命值、弓兵杀伤力和骑兵杀伤力到目标颜色。",
        ["MAX"] = "满级", ["Grey"] = "灰", ["Green"] = "绿", ["Blue"] = "蓝", ["Purple"] = "紫", ["Orange"] = "橙", ["Red"] = "红",
        // Settings page
        ["Emulator connection, timing and notifications."] = "模拟器连接、时序和通知。",
        ["CONNECTION"] = "连接", ["ADB path"] = "ADB 路径", ["Device"] = "设备", ["Telegram chat ID"] = "Telegram 聊天 ID",
        ["Telegram bot token"] = "Telegram 机器人令牌", ["TIMING"] = "时序", ["Transition delay (ms)"] = "切换延迟（毫秒）",
        ["Unknown retries"] = "未知结果重试次数", ["ADB restart (min)"] = "ADB 重启间隔（分钟）", ["Max stones / hour"] = "每小时最多精炼石",
        ["Max stones / hour paces the loop (0 = as fast as the game allows). Transition delay is the minimum wait after every tap before the screen is read."] = "“每小时最多精炼石”控制节奏（0 = 游戏允许的最快速度）。“切换延迟”是每次点击后读取屏幕前的最短等待。",
        ["Detect emulator"] = "检测模拟器",
        ["Detect emulator finds MuMu, LDPlayer, BlueStacks, Nox or MEmu and fills the two fields; start the emulator first."] = "“检测模拟器”会查找 MuMu、雷电、BlueStacks、夜神或逍遥模拟器并自动填写上面两项；请先启动模拟器。",
        ["Detecting the emulator…"] = "正在检测模拟器…",
        ["Detected {0}: {1}, device {2}."] = "已检测到 {0}：{1}，设备 {2}。",
        ["{0} is installed but no device is online; start the emulator and detect again."] = "已安装 {0}，但没有在线设备；请启动模拟器后再次检测。",
        ["No emulator was found. Install MuMu Player or LDPlayer, or enter the adb path by hand."] = "未找到模拟器。请安装 MuMu 模拟器或雷电模拟器，或手动填写 adb 路径。",
        ["The saved ADB path does not exist; detecting the emulator."] = "保存的 ADB 路径不存在；正在检测模拟器。",
        ["LANGUAGE"] = "语言", ["Language"] = "语言", ["English"] = "English", ["Chinese"] = "中文",
        ["The language changes after the app restarts."] = "语言将在重新启动应用后生效。",
        ["Save settings"] = "保存设置", ["Test Telegram"] = "测试 Telegram",
        ["Enter the Telegram bot token and chat ID first."] = "请先填写 Telegram 机器人令牌和聊天 ID。", ["Telegram"] = "Telegram",
        ["Test message sent successfully."] = "测试消息发送成功。", ["Telegram rejected the request: "] = "Telegram 拒绝了请求：", ["Telegram error"] = "Telegram 错误",
        ["Restart now to switch the language?"] = "现在重新启动以切换语言？",
        // Diagnostics page
        ["Check what the detector sees before a run, and review frames it could not read."] = "运行前检查检测器看到的内容，并查看无法识别的画面。",
        ["Probe screen"] = "探测屏幕", ["Open folder"] = "打开文件夹", ["Refresh"] = "刷新",
        ["Probe captures one frame, reports every row plus the stone count, and taps nothing."] = "探测会截取一帧画面，报告每一行和精炼石数量，不会点击任何东西。",
        ["SAVED FRAMES"] = "已保存画面", ["Saved"] = "保存时间", ["Reason"] = "原因", ["Size"] = "大小", ["PREVIEW"] = "预览",
        ["Could not open: "] = "无法打开：",
        // History page
        ["Every run writes a log file; the last 30 are kept."] = "每次运行都会写入日志文件，保留最近 30 个。",
        ["Open selected"] = "打开所选", ["RUNS"] = "运行记录", ["Started"] = "开始时间", ["Duration"] = "时长", ["Rate / h"] = "速率/小时",
        ["Ended with"] = "结束状态", ["Stopped without a closing message (window closed or process killed)."] = "无结束消息（窗口被关闭或进程被终止）。",
        // Crash handler
        ["The controller was stopped because the window hit an error:"] = "窗口发生错误，控制器已停止：",
        ["Details were written to "] = "详细信息已写入 ",
    };
}
