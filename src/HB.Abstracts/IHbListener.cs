using System;

namespace HB.Abstracts
{
    public interface IHbListener
    {
        HbInvocationResult OnInvoking(System.Reflection.MethodBase method, object instance, object[] parameters);
        HbInvocationResult OnInvoked(System.Reflection.MethodBase method, object instance, object result);
        HbInvocationResult OnCatch(System.Reflection.MethodBase method, object instance, Exception ex);
    }
}
