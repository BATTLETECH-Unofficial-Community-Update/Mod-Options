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
                    // The setting still takes effect only after a restart, but a mod that registered a callback
                    // hears about it too. A failing callback is logged by NotifyChanged, as on the live path.
                    ModOptionsRegistry.NotifyChanged(manifest.ModId, opt.Key, val);
                    summary.RestartRequiredCount++;
                    continue;
                }

                bool reflected = !string.IsNullOrEmpty(opt.ReflectType)
                    && !string.IsNullOrEmpty(opt.ReflectMember)
                    && TrySetMemberValue(opt.ReflectType, opt.ReflectMember, val);
                bool callbackInvoked = ModOptionsRegistry.NotifyChanged(manifest.ModId, opt.Key, val);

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
                    if (currentType.IsValueType) return false;
                }

                return SetMember(currentType, target, parts[parts.Length - 1], rawValue);
            }
            catch (Exception ex)
            {
                ModEntry.Log("Live reload failed for " + typeName + "." + memberPath + ": " + ex.Message);
                return false;
            }
        }

        internal static Type FindType(string typeName)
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

        private static MemberInfo FindMember(Type type, bool isStatic, string name)
        {
            BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly
                | (isStatic ? BindingFlags.Static : BindingFlags.Instance);
            for (Type cur = type; cur != null; cur = cur.BaseType)
            {
                FieldInfo fi = cur.GetField(name, flags);
                if (fi != null) return fi;
                PropertyInfo pi = cur.GetProperty(name, flags);
                if (pi != null && pi.GetIndexParameters().Length == 0) return pi;
            }
            return null;
        }

        private static object GetMember(Type type, object instance, string name)
        {
            if (instance is IDictionary dict)
            {
                Type[] kv = GetDictionaryTypes(dict.GetType());
                object k = kv != null ? ConvertForTarget(name, kv[0]) : name;
                return dict.Contains(k) ? dict[k] : null;
            }

            MemberInfo member = FindMember(type, instance == null, name);
            if (member is FieldInfo fi) return fi.GetValue(instance);
            if (member is PropertyInfo pi && pi.CanRead) return pi.GetValue(instance, null);
            return null;
        }

        private static bool SetMember(Type type, object instance, string name, object rawValue)
        {
            if (instance is IDictionary dict)
            {
                if (dict.IsReadOnly) return false;
                Type[] kv = GetDictionaryTypes(dict.GetType());
                object k = kv != null ? ConvertForTarget(name, kv[0]) : name;
                object v = kv != null ? ConvertForTarget(rawValue, kv[1]) : rawValue;
                dict[k] = v;
                return true;
            }

            MemberInfo member = FindMember(type, instance == null, name);
            if (member is FieldInfo fi)
            {
                if (fi.IsInitOnly || fi.IsLiteral) return false;
                fi.SetValue(instance, ConvertForTarget(rawValue, fi.FieldType));
                return true;
            }
            if (member is PropertyInfo pi && pi.CanWrite)
            {
                pi.SetValue(instance, ConvertForTarget(rawValue, pi.PropertyType), null);
                return true;
            }
            return false;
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
