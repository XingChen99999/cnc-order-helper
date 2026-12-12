using System;
using System.IO;
using System.Reflection;

static class UpdaterResourceResolver
{
    static bool installed;

    public static void Install()
    {
        if (installed) return;
        installed = true;
        AppDomain.CurrentDomain.AssemblyResolve += Resolve;
    }

    static Assembly Resolve(object sender, ResolveEventArgs args)
    {
        string name = new AssemblyName(args.Name).Name + ".dll";
        string resourceName = "CncOrderHelper.Updater." + name;
        using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
        {
            if (stream == null) return null;
            byte[] bytes = new byte[stream.Length];
            int offset = 0;
            while (offset < bytes.Length)
            {
                int read = stream.Read(bytes, offset, bytes.Length - offset);
                if (read <= 0) break;
                offset += read;
            }
            return Assembly.Load(bytes);
        }
    }
}
