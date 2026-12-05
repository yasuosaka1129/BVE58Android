using System;

namespace UnityEngine
{
    public class AndroidJavaObject : IDisposable
    {
        public AndroidJavaObject(string className, params object[] args) { }
        public virtual T Call<T>(string methodName, params object[] args)
        {
            object value = typeof(T) == typeof(string) ? "android-jni-stub" : default(T);
            return (T)value;
        }
        public void Dispose() { }
    }

    public class AndroidJavaClass : AndroidJavaObject
    {
        public AndroidJavaClass(string className) : base(className) { }
        public T CallStatic<T>(string methodName, params object[] args)
        {
            object value = typeof(T) == typeof(string) ? "android-jni-stub" : default(T);
            return (T)value;
        }
        public T GetStatic<T>(string fieldName)
        {
            return default(T);
        }
    }

    public sealed class AndroidJavaException : Exception
    {
        public AndroidJavaException(string message) : base(message) { }
    }
}
