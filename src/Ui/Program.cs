using Kingshot.Ui;

ApplicationConfiguration.Initialize();

// Whatever kills the UI must not leave the controller running blind. The controller also watches
// our process id, so even an access violation (which no handler can catch) ends the run.
Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
Application.ThreadException += (_, e) => MainForm.HandleFatal(e.Exception);
AppDomain.CurrentDomain.UnhandledException += (_, e) => MainForm.HandleFatal(e.ExceptionObject as Exception);

L.Language = Settings.Load().Language;
var langArg = args.FirstOrDefault(a => a.StartsWith("--lang=", StringComparison.OrdinalIgnoreCase));
if (langArg is not null) L.Language = langArg[7..] == "zh" ? "zh" : "en"; // preview a language without saving it
var pageArg = args.FirstOrDefault(a => a.StartsWith("--page=", StringComparison.OrdinalIgnoreCase));
Application.Run(new MainForm(autoStart: args.Contains("--start", StringComparer.OrdinalIgnoreCase), startPage: pageArg?[7..]));
