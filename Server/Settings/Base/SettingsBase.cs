using LmpCommon.Xml;
using Server.Context;
using Server.Log;
using Server.System;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Server.Settings.Base
{
    public abstract class SettingsBase<T> : ISettings
        where T : class, new()
    {
        protected abstract string Filename { get; }
        public string SettingsPath => Path.Combine(ServerContext.ConfigDirectory, Filename);
        public static T SettingsStore { get; private set; } = new T();

        protected SettingsBase()
        {
            if (!FileHandler.FolderExists(ServerContext.ConfigDirectory))
                FileHandler.FolderCreate(ServerContext.ConfigDirectory);
        }

        public virtual void Load()
        {
            if (!File.Exists(SettingsPath))
                LunaXmlSerializer.WriteToXmlFile(Activator.CreateInstance(typeof(T)), Path.Combine(ServerContext.ConfigDirectory, Filename));

            try
            {
                SettingsStore = LunaXmlSerializer.ReadXmlFromPath(typeof(T), SettingsPath) as T;
                Save(); //We call the save to add the new settings into the file
            }
            catch (Exception)
            {
                LunaLog.Fatal($"Error while trying to read {SettingsPath}. Default settings will be used. Please remove the file so a new one can be generated");
            }
        }

        /// <summary>
        /// What the settings file says, which can differ from what the server is running with.
        /// </summary>
        public T Read() => LunaXmlSerializer.ReadXmlFromPath(typeof(T), SettingsPath) as T ?? new T();

        /// <summary>
        /// Changes the settings file, not the settings the server is running with, and returns what differs.
        /// </summary>
        public IReadOnlyList<string> Edit(Action<T> change)
        {
            var settings = Read();
            var properties = typeof(T).GetProperties();
            var before = properties.Select(p => p.GetValue(settings)).ToArray();
            change(settings);
            LunaXmlSerializer.WriteToXmlFile(settings, SettingsPath);
            return properties.Select((p, i) => (p.Name, Before: before[i], After: p.GetValue(settings)))
                .Where(v => !Equals(v.Before, v.After))
                .Select(v => $"{v.Name}: {(v.Before is "" ? "(empty)" : v.Before)} -> {(v.After is "" ? "(empty)" : v.After)}").ToList();
        }

        public void Save()
        {
            LunaXmlSerializer.WriteToXmlFile(SettingsStore, SettingsPath);
        }
    }
}
