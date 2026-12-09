using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using ModOptions.Core;

namespace ModOptions
{
    internal static class LiveReloadApplier
    {
        public struct ApplySummary
        {
            public int SavedCount;
            public int LiveAppliedCount;
            public int RestartRequiredCount;
        }

        public static ApplySummary Apply(ModOptionsManifest manifest, IDictionary<string, object> changes)
        {
            var summary = new ApplySummary();
            if (manifest == null || changes == null || changes.Count == 0)
                return summary;

            ModOptionsStore.SaveValues(manifest, changes);
            summary.SavedCount = changes.Count;

            for (int i = 0; i < manifest.Options.Count; i++)
            {
                OptionDescriptor opt = manifest.Options[i];
                object val;
                if (!changes.TryGetValue(opt.Key, out val))
                    continue;

                if (opt.ApplyMode == ApplyMode.Restart)
                {
                    summary.RestartRequiredCount++;
                    continue;
                }

                ModOptionsRegistry.NotifyChanged(manifest.ModId, opt.Key, val);

                if (!string.IsNullOrEmpty(opt.ReflectType) && !string.IsNullOrEmpty(opt.ReflectMember))
                {
                    if (TrySetMemberValue(opt.ReflectType, opt.ReflectMember, val))
                        summary.LiveAppliedCount++;
                    else
                        summary.RestartRequiredCount++;
                }
                else
                {
                    summary.LiveAppliedCount++;
                }
            }

            return summary;
        }

        private static bool TrySetMemberValue(string typeName, string memberPath, object rawValue)
        {
            try
            {
                Type type = FindType(typeName);
                if (type == null) return false;

                string[] parts = memberPath.Split('.');
                object target = null;
                Type currentType = type;

                for (int i = 0; i < parts.Length - 1; i++)
                {
                    target = GetMember(currentType, target, parts[i]);
                    if (target == null) return false;
                    currentType = target.GetType();
                }

                return SetMember(currentType, target, parts[parts.Length - 1], rawValue);
            }
            catch (Exception ex)
            {
                ModEntry.Log("Live reload failed for " + typeName + "." + memberPath + ": " + ex.Message);
                return false;
            }
        }

        private static Type FindType(string typeName)
        {
            Type t = Type.GetType(typeName, false);
            if (t != null) return t;
            Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < asms.Length; i++)
            {
                t = asms[i].GetType(typeName, false);
                if (t != null) return t;
            }
            return null;
        }

        private static object GetMember(Type type, object instance, string name)
        {
            BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | (instance == null ? BindingFlags.Static : BindingFlags.Instance);
            FieldInfo fi = type.GetField(name, flags);
            if (fi != null) return fi.GetValue(instance);
            PropertyInfo pi = type.GetProperty(name, flags);
            if (pi != null && pi.CanRead) return pi.GetValue(instance, null);
            return null;
        }

        private static bool SetMember(Type type, object instance, string name, object rawValue)
        {
            BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | (instance == null ? BindingFlags.Static : BindingFlags.Instance);
            FieldInfo fi = type.GetField(name, flags);
            if (fi != null)
            {
                object converted = ConvertForTarget(rawValue, fi.FieldType);
                fi.SetValue(instance, converted);
                return true;
            }
            PropertyInfo pi = type.GetProperty(name, flags);
            if (pi != null && pi.CanWrite)
            {
                object converted = ConvertForTarget(rawValue, pi.PropertyType);
                pi.SetValue(instance, converted, null);
                return true;
            }
            return false;
        }

        private static object ConvertForTarget(object raw, Type targetType)
        {
            if (raw == null) return null;
            Type underlying = Nullable.GetUnderlyingType(targetType) ?? targetType;
            if (underlying.IsInstanceOfType(raw)) return raw;
            if (underlying.IsEnum)
                return Enum.Parse(underlying, Convert.ToString(raw, CultureInfo.InvariantCulture), true);
            return Convert.ChangeType(raw, underlying, CultureInfo.InvariantCulture);
        }
    }
}
