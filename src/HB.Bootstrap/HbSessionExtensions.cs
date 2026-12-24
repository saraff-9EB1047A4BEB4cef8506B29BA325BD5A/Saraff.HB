using HB.Contracts;

namespace HB.Bootstrap
{
    public static class HbSessionExtensions
    {
        public static T GetService<T>(this IHbSession session)
        {
            return (T)session.GetService(typeof(T));
        }
    }
}
