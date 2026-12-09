using System;
using System.Collections;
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
            public int NextLoadAppliedCount;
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

                bool callbackInvoked = ModOptionsRegistry.NotifyChanged(manifest.ModId, opt.Key, val);
                bool reflected = !string.IsNullOrEmpty(opt.ReflectType)
                    && !string.IsNullOrEmpty(opt.ReflectMember)
                    && TrySetMemberValue(opt.ReflectType, opt.ReflectMember, val);

                if (callbackInvoked || reflected)
                {
                    if (opt.ApplyMode == ApplyMode.NextLoad) summary.NextLoadAppliedCount++;
                    else summary.LiveAppliedCount++;
                }
                else
                {
                    summary.RestartRequiredCount++;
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
            var dict = instance as IDictionary;
            if (dict != null)
            {
                object k = ConvertDictionaryKey(dict.GetType(), name);
                return dict.Contains(k) ? dict[k] : null;
            }

            BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly
                | (instance == null ? BindingFlags.Static : BindingFlags.Instance);
            for (Type cur = type; cur != null; cur = cur.BaseType)
            {
                FieldInfo fi = cur.GetField(name, flags);
                if (fi != null) return fi.GetValue(instance);
                PropertyInfo pi = cur.GetProperty(name, flags);
                if (pi != null && pi.CanRead) return pi.GetValue(instance, null);
            }
            return null;
        }

        private static bool SetMember(Type type, object instance, string name, object rawValue)
        {
            var dict = instance as IDictionary;
            if (dict != null)
            {
                Type[] kv = GetDictionaryTypes(dict.GetType());
                object k = kv != null && kv[0] != typeof(object) ? ConvertForTarget(name, kv[0]) : name;
                object v = kv != null && kv[1] != typeof(object) ? ConvertForTarget(rawValue, kv[1]) : rawValue;
                dict[k] = v;
                return true;
            }

            BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly
                | (instance == null ? BindingFlags.Static : BindingFlags.Instance);
            for (Type cur = type; cur != null; cur = cur.BaseType)
            {
                FieldInfo fi = cur.GetField(name, flags);
                if (fi != null)
                {
                    fi.SetValue(instance, ConvertForTarget(rawValue, fi.FieldType));
                    return true;
                }
                PropertyInfo pi = cur.GetProperty(name, flags);
                if (pi != null && pi.CanWrite)
                {
                    pi.SetValue(instance, ConvertForTarget(rawValue, pi.PropertyType), null);
                    return true;
                }
            }
            return false;
        }

        private static object ConvertDictionaryKey(Type dictType, string key)
        {
            Type[] kv = GetDictionaryTypes(dictType);
            return kv != null && kv[0] != typeof(object) ? ConvertForTarget(key, kv[0]) : key;
        }

        private static Type[] GetDictionaryTypes(Type dictType)
        {
            Type[] ifaces = dictType.GetInterfaces();
            for (int i = 0; i < ifaces.Length; i++)
            {
                if (ifaces[i].IsGenericType && ifaces[i].GetGenericTypeDefinition() == typeof(IDictionary<,>))
                    return ifaces[i].GetGenericArguments();
            }
            return null;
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
