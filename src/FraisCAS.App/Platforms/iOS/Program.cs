using UIKit;

namespace FraisCAS;

/// <summary>iOS entry point.</summary>
public class Program
{
    /// <summary>Starts the UIKit application loop with <see cref="AppDelegate"/>.</summary>
    /// <param name="args">The command-line arguments.</param>
    static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));
}
