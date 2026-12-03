using System;
using System.Windows.Forms;

namespace RunManager
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
#if NET
            Application.SetHighDpiMode(HighDpiMode.SystemAware);
#endif
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
