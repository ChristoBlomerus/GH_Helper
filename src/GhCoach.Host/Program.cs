using System.Text;
using GhCoach.Host;
using GhCoach.Setup;

// Usage: see HostOptions.Usage. stdout carries protocol lines only; anything else goes to stderr.
// Exit codes: 0 ok, 1 runtime error, 2 usage (docs/phase-1-plan.md §3.1).
if (args is ["mod", .. var modArgs])
{
    // An install or remove is over in well under a second; stopping it half way is what leaves a game folder in between.
    Console.CancelKeyPress += (_, e) => e.Cancel = true;
    return ModCommand.Run(modArgs, Console.Out, Console.Error, new WindowsSteamRegistry(), new GameProcessProbe(),
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "game-mod")));
}

if (args is ["agree", .. var agreeArgs])
    return AgreeCommand.Run(agreeArgs, Console.Out, Console.Error);

if (args is ["outlook", .. var outlookArgs])
    return OutlookCommand.Run(outlookArgs, Console.Out, Console.Error);

if (args is ["advise", .. var adviseArgs])
    return AdviseCommand.Run(adviseArgs, Console.Out, Console.Error);

if (args is ["review", .. var reviewArgs])
    return ReviewCommand.Run(reviewArgs, Console.Out, Console.Error);

if (args is ["team", .. var teamArgs])
    return TeamCommand.Run(teamArgs, Console.Out, Console.Error);

if (args is ["selfplay", .. var selfPlayArgs])
    return SelfPlayCommand.Run(selfPlayArgs, Console.Out, Console.Error);

var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
if (!HostOptions.TryParse(args, userProfile, localAppData, out var options, out var error) || options is null)
{
    Console.Error.WriteLine(error);
    Console.Error.WriteLine(HostOptions.Usage);
    return 2;
}

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    try
    {
        cancellation.Cancel();
    }
    catch (ObjectDisposedException)
    {
        // The host has already finished and is being torn down.
    }
};

var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
using var stdin = new StreamReader(Console.OpenStandardInput(), utf8);
using var stdout = new StreamWriter(Console.OpenStandardOutput(), utf8) { NewLine = "\n" };
return await HostApp.RunAsync(options, stdin, stdout, Console.Error, TimeProvider.System, cancellation.Token);
