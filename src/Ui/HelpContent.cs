namespace Kingshot.Ui;

/// <summary>The in-app help, as (heading, paragraphs) sections in both languages.</summary>
public static class HelpContent
{
    public sealed record Section(string Heading, string[] Paragraphs);

    public static Section[] Get() => L.Chinese ? Chinese : English;

    static readonly Section[] English =
    {
        new("What this app does", new[]
        {
            "It plays the pet refinement screen in Kingshot for you through an Android emulator. It reads the six stat bars from screenshots, presses Refine, judges each roll, and presses Retry or Replace until each stat reaches the colour you chose. It then moves on to the next pet.",
            "It never touches anything outside the pet screen, and it stops safely when stones run out, when the Get More popup appears, or when you press Stop.",
        }),
        new("Modes (Plan page)", new[]
        {
            "Priority mode: works on the pet currently shown. Refines the six stats in your priority order until each reaches the priority colour, then stops.",
            "Auto chain: for each pet in the chain, first does an overall refinement until every stat is at least the overall colour, then a priority refinement until each stat reaches the priority colour, then taps the next-pet arrow. Runs through the number of pets you set.",
            "Auto chain + promote priority: the recommended mode for a full roster. Phase 1 brings the first three stats of your priority list to the priority colour on every pet. Phase 2 goes back to pet 1 and does the remaining three stats on every pet. Spreading the work this way gets every pet the stats that matter most before spending stones on the rest.",
            "Auto chain + promote 3 stats: like phase 1 only, for Infantry Health, Archer Lethality and Cavalry Lethality, across every pet.",
        }),
        new("Priority order and phases", new[]
        {
            "The list on the Plan page is the order stats are worked on. In the promote mode, items 1 to 3 are phase 1 and items 4 to 6 are phase 2; the dashed line in the list marks the split. Use Move up and Move down to reorder.",
            "Start every chain run with the game on pet 1. Pets whose stats are already at the target are skipped in a few seconds each, so a chain can be restarted at any time without harm.",
        }),
        new("Stop colours", new[]
        {
            "Each stat bar in the game has a colour: Grey, Green, Blue, Purple, Orange, Red, and MAX when the bar is full and glowing. Priority stops at is the colour each priority stat must reach. Overall stops at is the colour every stat must reach in the overall step of a chain. MAX means the exact cap, for example 17.4% of 17.4%.",
        }),
        new("Stone floor and pace", new[]
        {
            "Stone floor stops the run when the stone counter read from the screen drops below the number you set. 0 turns it off. It needs OCR on.",
            "Max stones / hour on the Settings page limits how fast stones are spent. 0 means as fast as the game allows. Leave it at the default unless you have a reason to change it.",
        }),
        new("OCR and the probe", new[]
        {
            "With OCR on, the app reads the percentage text next to each bar to confirm MAX exactly and to read the stone counter. It uses the OCR built into Windows; if Windows says no language pack is available, add English under Settings > Time & Language > Language and include the optional OCR feature.",
            "Probe screen on the Diagnostics page takes one screenshot and shows what the app sees for every row plus the stone count, without pressing anything. Use it after setup and whenever results look wrong.",
        }),
        new("While a run is going", new[]
        {
            "The Run page shows stones left, stones used, the rate, progress through the chain, the current pet's bars with the stat being refined marked, a small live picture of the emulator with the detection areas drawn, the chain map, and the activity log with filters.",
            "Pause stops at the next safe point and Resume continues. Stop after step finishes the current action and exits, which is the right way to stop. Closing the window also stops the controller.",
            "A Telegram bot token and chat ID on the Settings page send you a message when a phase completes, when the run stops, and a screenshot when it hits an error.",
        }),
        new("If something is wrong", new[]
        {
            "No device found: start the emulator first, then press Detect emulator on the Settings page.",
            "A warning about the screen size: set the emulator display to a portrait 9:16 size such as 540 x 960.",
            "Result screen did not appear: the game is not on the pet refinement screen, or a popup is open. Open the pet screen and start again.",
            "Stones are not read or MAX is wrong: run Probe screen and check the rows; if OCR is unavailable, install the Windows language pack.",
            "Every frame the detector could not read is saved on the Diagnostics page, and every run writes a log file listed on the History page.",
        }),
    };

    static readonly Section[] Chinese =
    {
        new("这个程序做什么", new[]
        {
            "它通过安卓模拟器替你操作 Kingshot 的宠物精炼界面：从截图中读取六条属性条，点击“精炼”，判断每次结果，然后点击“重试”或“替换”，直到每项属性达到你选择的颜色，再切换到下一只宠物。",
            "它只在宠物界面内操作；精炼石用完、出现“获取更多”弹窗或你点击停止时，都会安全停止。",
        }),
        new("模式（计划页）", new[]
        {
            "优先模式：只处理当前显示的宠物。按优先顺序精炼六项属性，直到每项达到优先目标颜色，然后停止。",
            "自动链：对链中的每只宠物，先做总体精炼直到所有属性至少达到总体目标颜色，再按优先顺序精炼到优先目标颜色，然后点击下一只宠物的箭头。按你设定的宠物数量依次进行。",
            "自动链 + 优先提升：推荐用于整队宠物。阶段 1：在每只宠物上把优先列表的前三项属性精炼到优先目标颜色。阶段 2：回到第 1 只宠物，对每只宠物精炼其余三项。这样能先让每只宠物拿到最重要的属性，再把精炼石花在其余属性上。",
            "自动链 + 提升 3 项属性：相当于只做阶段 1，针对步兵生命值、弓兵杀伤力和骑兵杀伤力，遍历每只宠物。",
        }),
        new("优先顺序与阶段", new[]
        {
            "计划页的列表就是处理属性的顺序。在优先提升模式下，第 1–3 项为阶段 1，第 4–6 项为阶段 2；列表中的虚线表示分界。用“上移”“下移”调整顺序。",
            "每次链式运行前，请把游戏停在第 1 只宠物。属性已达标的宠物会在几秒内被跳过，所以随时可以重新开始，不会有损失。",
        }),
        new("目标颜色", new[]
        {
            "游戏中每条属性条有一种颜色：灰、绿、蓝、紫、橙、红，以及属性条满格并发光时的“满级”。“优先属性目标”是每项优先属性必须达到的颜色；“总体目标”是链式运行中总体精炼步骤里所有属性必须达到的颜色。“满级”指精确达到上限，例如 17.4%/17.4%。",
        }),
        new("精炼石下限与节奏", new[]
        {
            "“精炼石下限”：当从屏幕读取的精炼石数量低于设定值时停止运行。0 表示关闭。需要开启 OCR。",
            "设置页的“每小时最多精炼石”限制消耗速度。0 表示游戏允许的最快速度。没有特别原因请保持默认值。",
        }),
        new("OCR 与探测", new[]
        {
            "开启 OCR 后，程序会读取属性条旁的百分比文字来精确确认满级，并读取精炼石数量。它使用 Windows 自带的 OCR；如果提示没有语言包，请在 Windows 设置 > 时间和语言 > 语言 中添加英语，并勾选可选的 OCR 功能。",
            "诊断页的“探测屏幕”会截取一张画面，显示程序对每一行的识别结果和精炼石数量，不会点击任何东西。安装后以及结果异常时请使用它。",
        }),
        new("运行过程中", new[]
        {
            "运行页显示剩余精炼石、已用数量、速率、链式进度、当前宠物的属性条（正在精炼的属性有标记）、带检测框的模拟器小画面、宠物链地图，以及可筛选的活动日志。",
            "“暂停”会在下一个安全点停下，“继续”恢复运行。“完成当前步骤后停止”会做完当前操作再退出，这是正确的停止方式。关闭窗口也会停止控制器。",
            "在设置页填写 Telegram 机器人令牌和聊天 ID 后，阶段完成、运行停止时会收到消息，出错时会收到截图。",
        }),
        new("出现问题时", new[]
        {
            "找不到设备：先启动模拟器，再点击设置页的“检测模拟器”。",
            "提示屏幕尺寸警告：把模拟器分辨率设为竖屏 9:16，例如 540 x 960。",
            "“结果画面未出现”：游戏不在宠物精炼界面，或有弹窗打开。打开宠物界面后重新开始。",
            "精炼石读不到或满级判断错误：运行“探测屏幕”检查各行；如果 OCR 不可用，请安装 Windows 语言包。",
            "程序无法识别的画面都会保存在诊断页；每次运行的日志文件都列在历史页。",
        }),
    };
}
