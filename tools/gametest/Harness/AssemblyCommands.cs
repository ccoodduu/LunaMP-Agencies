using LmpClient.Extensions;
using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;

namespace LmpTestHarness
{
    public static class AssemblyCommands
    {
        private const string Name = "LmpTestMade";

        /// <summary>
        /// Another thread makes assemblies while this one lists them, until Mono lists one of the new ones as if it came from a file. Then LMP
        /// goes through the types of all. Returns how many were made, and how many of them look like files.
        /// </summary>
        public static object ListWhileMaking(string[] args)
        {
            int made = 0, disguised = 0, most = int.Parse(args[0]);
            while (disguised == 0 && made < most)
            {
                var first = made;
                var maker = new Thread(() =>
                {
                    for (var i = first; i < first + 100; i++)
                    {
                        var assembly = AppDomain.CurrentDomain.DefineDynamicAssembly(new AssemblyName(Name + i), AssemblyBuilderAccess.Run);
                        assembly.DefineDynamicModule(Name).DefineType(Name).CreateType();
                    }
                });
                maker.Start();
                while (maker.IsAlive) AppDomain.CurrentDomain.GetAssemblies();
                made += 100;
                disguised = AppDomain.CurrentDomain.GetAssemblies().Count(a => !(a is AssemblyBuilder) && a.GetName().Name.StartsWith(Name));
            }

            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies()) assembly.GetLoadableTypes().Count();
            return new[] { made, disguised };
        }
    }
}
