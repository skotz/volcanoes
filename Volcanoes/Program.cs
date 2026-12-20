using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

#if WINDOWS
using System.Windows.Forms;
using Volcano.Search;
using Volcano.Engine;
using Volcano.Neural;
#else

using Volcano.Engine;
using Volcano.Neural;
using Volcano.Search;

#endif

namespace Volcano
{
    internal static class Program
    {
        /// <summary>
        /// The main entry point for the application.
        /// </summary>
#if WINDOWS
        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Any(a => string.Equals(a, "book", StringComparison.OrdinalIgnoreCase)))
            {
                RunBook();
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new GameForm(args));
        }

        private static void RunBook()
        {
            Console.Beep(800, 100);
            var book = new OpeningBook("new-book.dat");
            book._secondaryBook = new OpeningBook("Books\\openings-v4-gcnii-20k.dat");
            book.OnStatusUpdate += (completed, total, message) =>
            {
                Console.WriteLine("[" + DateTime.Now.ToString("M/d/yy HH:mm:ss") + "] " + (string.IsNullOrEmpty(message) ? completed + " / " + total : message));
            };

            book.Extend(50, 10000, 10000, false, true, "skotz");

            Console.Beep(1600, 100);
            Console.WriteLine("done");
        }
#else

        private static void Main(string[] args)
        {
            if (args.Any(a => string.Equals(a, "book", StringComparison.OrdinalIgnoreCase)))
            {
                BuildBook();
                return;
            }

            if (!args.Any(a => string.Equals(a, "train", StringComparison.OrdinalIgnoreCase)))
            {
                Console.WriteLine("This headless build only supports training. Run with the 'train' or 'book' argument.");
                return;
            }

            AlphaZeroLog.WriteLine = Console.WriteLine;
            StaticWinSearch.Enabled = true;
            StaticBoardSlim.Enabled = true;

            var engine = new AlphaZeroGraphEngine(true);
            engine.OnDebug += (sender, status) => Console.WriteLine(status?.Summary);
            engine.Train();
        }

        private static void BuildBook()
        {
            const string bookLocation = "linux-book.dat";
            const int simulations = 20000;

            AlphaZeroLog.WriteLine = Console.WriteLine;
            StaticWinSearch.Enabled = true;
            StaticBoardSlim.Enabled = true;

            var timer = Stopwatch.StartNew();

            var book = new OpeningBook(bookLocation);
            book.OnStatusUpdate += (completed, total, message) =>
            {
                Console.WriteLine("[" + DateTime.Now.ToString("M/d/yy HH:mm:ss") + "] " + (string.IsNullOrEmpty(message) ? completed + " / " + total : message) + $" ({timer.Elapsed.ToString(@"h\:mm\:ss")} elapsed)");
            };

            book.Generate(50, simulations, simulations, false, true);

            File.Copy(bookLocation, bookLocation + "." + DateTime.Now.ToString("yyyyMMddHHmmss") + ".bak");

            book.Extend(50, simulations, simulations, false, true, null);

            Console.WriteLine("done");
        }

#endif
    }
}