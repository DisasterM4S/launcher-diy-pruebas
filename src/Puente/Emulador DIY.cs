// "Emulador DIY.exe", the name the app had until 0.3.43: opens Launcher DIY.exe, which is beside it. The versions that are
// already installed start it after updating, and the shortcuts made for them go on working.
// Subir-Version.ps1 compiles it with the C# compiler of Windows, so only C# 5 here.
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("Launcher DIY")]
[assembly: AssemblyProduct("Launcher DIY")]

static class Bridge
{
    [STAThread]
    static void Main()
    {
        string folder = AppDomain.CurrentDomain.BaseDirectory;
        string program = Path.Combine(folder, "Launcher DIY.exe");
        try
        {
            using (Process.Start(new ProcessStartInfo(program) { WorkingDirectory = folder, UseShellExecute = false })) { }
        }
        catch (Exception error)
        {
            MessageBox.Show("Emulador DIY ahora se llama Launcher DIY, y no se ha podido abrir.\n\n" + program + "\n" + error.Message, "Launcher DIY");
        }
    }
}
