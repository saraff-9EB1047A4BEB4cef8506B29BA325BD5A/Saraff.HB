using System.ComponentModel;
using System.Reflection;
using System.Threading.Tasks;
using HB.Abstracts;
using HB.Contracts;
using HB.Localization;

namespace HB.Bootstrap
{
    public sealed class HbListener : Component, IHbListener
    {
        private readonly IHbSessionContext? _context;

        public HbListener()
        {
        }

        public HbListener(IHbSessionContext context)
        {
            _context = context;
        }

        public HbInvocationResult OnInvoking(MethodBase method, object instance, object[] parameters)
        {
            if (_context is not null)
            {
                foreach (var role in GetRequiredRoles(method, instance))
                {
                    if (!_context.Principal.IsInRole(role))
                    {
                        return Deny(method, HbText.Format(HbKeys.Errors.RoleRequired, role));
                    }
                }
            }

            return HbInvocationResult.NotHandled;
        }

        public HbInvocationResult OnInvoked(MethodBase method, object instance, object result)
        {
            return HbInvocationResult.NotHandled;
        }

        public HbInvocationResult OnCatch(MethodBase method, object instance, Exception ex)
        {
            var inner = ex;
            while (inner is TargetInvocationException { InnerException: not null } wrapper)
            {
                inner = wrapper.InnerException;
            }

            return ReferenceEquals(inner, ex)
                ? HbInvocationResult.NotHandled
                : HbInvocationResult.FromResult(inner);
        }

        private static HbInvocationResult Deny(MethodBase method, string message)
        {
            var exception = new HbException(message);
            if (method is MethodInfo methodInfo && typeof(Task).IsAssignableFrom(methodInfo.ReturnType))
            {
                if (methodInfo.ReturnType == typeof(Task))
                {
                    return HbInvocationResult.FromResult(Task.FromException(exception));
                }

                if (methodInfo.ReturnType.IsGenericType && methodInfo.ReturnType.GetGenericTypeDefinition() == typeof(Task<>))
                {
                    var fromException = typeof(Task)
                        .GetMethod(nameof(Task.FromException), 1, new[] { typeof(Exception) })!
                        .MakeGenericMethod(methodInfo.ReturnType.GetGenericArguments()[0]);
                    return HbInvocationResult.FromResult(fromException.Invoke(null, new object[] { exception }));
                }
            }

            throw exception;
        }

        private static IEnumerable<string> GetRequiredRoles(MethodBase method, object instance)
        {
            var roles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var implementationType = instance?.GetType();

            AddRoles(roles, method);
            AddRoles(roles, method.DeclaringType);

            if (implementationType is not null)
            {
                var implementationMethod = FindImplementationMethod(method, implementationType);
                AddRoles(roles, implementationMethod);
                AddRoles(roles, implementationType);
            }

            return roles;
        }

        private static void AddRoles(ISet<string> roles, MemberInfo? member)
        {
            if (member is null)
            {
                return;
            }

            foreach (var attribute in member.GetCustomAttributes(typeof(HbRequiresRoleAttribute), true))
            {
                if (attribute is HbRequiresRoleAttribute role)
                {
                    roles.Add(role.Role);
                }
            }
        }

        private static MethodInfo? FindImplementationMethod(MethodBase method, Type implementationType)
        {
            if (method is not MethodInfo methodInfo)
            {
                return null;
            }

            var declaringType = method.DeclaringType;
            if (declaringType is { IsInterface: true } && declaringType.IsAssignableFrom(implementationType))
            {
                try
                {
                    var map = implementationType.GetInterfaceMap(declaringType);
                    for (int i = 0; i < map.InterfaceMethods.Length; i++)
                    {
                        if (map.InterfaceMethods[i] == methodInfo)
                        {
                            return map.TargetMethods[i];
                        }
                    }
                }
                catch (ArgumentException)
                {
                }
            }

            var parameters = methodInfo.GetParameters().Select(p => p.ParameterType).ToArray();
            try
            {
                return implementationType.GetMethod(methodInfo.Name, parameters);
            }
            catch (AmbiguousMatchException)
            {
                return null;
            }
        }
    }
}
