using System;
using System.Threading;
using System.Windows;

namespace SSSPen;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        bool elevatedArg = Array.IndexOf(args, "--elevated") >= 0;

        // "Launch as administrator": при включённой настройке перезапускаемся с правами администратора (UAC)
        if (!elevatedArg && !Elevation.IsElevated() && AppSettings.Load().RunAsAdmin)
        {
            if (Elevation.RelaunchAsAdmin())
                return;
            // UAC отклонён -> продолжаем без прав администратора
        }

        Mutex mutex;
        try
        {
            mutex = new Mutex(true, "SSSPen_SingleInstance", out bool created);
            if (!created)
            {
                bool got = false;
                if (elevatedArg)
                {
                    // нас запустил предыдущий экземпляр (перезапуск от админа) — ждём, пока он закроется
                    try { got = mutex.WaitOne(8000); }
                    catch (AbandonedMutexException) { got = true; }
                }
                if (!got) return;   // уже запущена
            }
        }
        catch (UnauthorizedAccessException)
        {
            return;   // уже запущена копия с правами администратора
        }

        using (mutex)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            new AppController().Start();
            app.Run();
        }
    }
}
