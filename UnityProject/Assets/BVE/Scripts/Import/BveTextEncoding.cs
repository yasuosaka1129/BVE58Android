using System;
using System.Reflection;
using System.Text;

namespace BVE.Unity.Import
{
    /// <summary>
    /// Provides the legacy Japanese encoding used by many BVE 5 text assets.
    /// Registers System.Text.Encoding.CodePages when that optional assembly is present.
    /// </summary>
    public static class BveTextEncoding
    {
        private static bool providerRegistrationAttempted;

        public static Encoding GetEncoding(string name)
        {
            if (String.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Encoding name is required.", nameof(name));

            try
            {
                return Encoding.GetEncoding(name);
            }
            catch (Exception firstError)
            {
                TryRegisterCodePagesProvider();
                try
                {
                    return Encoding.GetEncoding(name);
                }
                catch (Exception secondError)
                {
                    throw new NotSupportedException(
                        "指定された文字コードを利用できません: " + name +
                        "。System.Text.Encoding.CodePages の導入が必要な場合があります。",
                        secondError ?? firstError);
                }
            }
        }

        public static Encoding GetCp932()
        {
            try
            {
                return Encoding.GetEncoding(932);
            }
            catch (Exception firstError)
            {
                TryRegisterCodePagesProvider();
                try
                {
                    return Encoding.GetEncoding(932);
                }
                catch (Exception secondError)
                {
                    throw new NotSupportedException(
                        "この実行環境ではCP932（Shift-JIS）を利用できません。" +
                        " System.Text.Encoding.CodePages の導入とAndroid実機での確認が必要です。",
                        secondError ?? firstError);
                }
            }
        }

        private static void TryRegisterCodePagesProvider()
        {
            if (providerRegistrationAttempted) return;
            providerRegistrationAttempted = true;

            try
            {
                Type providerType = Type.GetType(
                    "System.Text.CodePagesEncodingProvider, System.Text.Encoding.CodePages", false);
                if (providerType == null) return;

                PropertyInfo instanceProperty = providerType.GetProperty(
                    "Instance", BindingFlags.Public | BindingFlags.Static);
                if (instanceProperty == null) return;
                object provider = instanceProperty.GetValue(null, null);
                if (provider == null) return;

                MethodInfo[] methods = typeof(Encoding).GetMethods(
                    BindingFlags.Public | BindingFlags.Static);
                for (int i = 0; i < methods.Length; i++)
                {
                    MethodInfo method = methods[i];
                    if (!String.Equals(method.Name, "RegisterProvider", StringComparison.Ordinal))
                        continue;
                    ParameterInfo[] parameters = method.GetParameters();
                    if (parameters.Length != 1 ||
                        !parameters[0].ParameterType.IsInstanceOfType(provider))
                        continue;
                    method.Invoke(null, new[] { provider });
                    return;
                }
            }
            catch
            {
                // GetCp932 reports a clear unsupported-platform error if registration failed.
            }
        }
    }
}
