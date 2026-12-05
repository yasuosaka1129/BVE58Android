using System;
using System.Text;

internal static class AndroidConditionalProgram
{
    private static int Main()
    {
        try
        {
            string decoded = BveTextEncodingDecoder.Decode(
                Encoding.UTF8.GetBytes("Android conditional compile"), "Shift_JIS");
            if (string.IsNullOrEmpty(decoded))
                throw new InvalidOperationException("Android decoder bridge returned no text.");

            string normalized;
            if (!BveAndroidSafScenarioTree.TryNormalizeRelativePath(
                "Route\\\\main.map", out normalized) ||
                normalized != "Route/main.map")
                throw new InvalidOperationException("SAF relative path normalization failed.");

            if (BveAndroidSafScenarioTree.TryNormalizeRelativePath(
                "../../outside.map", out normalized))
                throw new InvalidOperationException("SAF traversal was accepted.");

            Console.WriteLine("Android-conditional C# compile checks passed (JNI calls are stubbed).");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }
}
