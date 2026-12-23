using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace LmpClient.Extensions
{
    public static class AssemblyExtension
    {
        public static IEnumerable<Type> GetLoadableTypes(this Assembly assembly)
        {
            if (assembly == null) throw new ArgumentNullException(nameof(assembly));
            if (IsMadeAtRuntime(assembly)) return Type.EmptyTypes;
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                return e.Types.Where(t => t != null);
            }
        }

        /// <summary>
        /// When one thread makes an assembly while another one lists them all, KSP's Mono lists the new one as if it came from a file, and
        /// does so from then on. The whole game ends when somebody asks it for its types. Its location is its name instead of a file.
        /// </summary>
        private static bool IsMadeAtRuntime(Assembly assembly) => assembly.IsDynamic || assembly.Location != "" && !File.Exists(assembly.Location);
    }
}
