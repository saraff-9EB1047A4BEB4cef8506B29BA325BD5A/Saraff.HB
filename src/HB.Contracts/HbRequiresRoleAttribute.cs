using System;

namespace HB.Contracts
{
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = true, Inherited = true)]
    public sealed class HbRequiresRoleAttribute : Attribute
    {
        public HbRequiresRoleAttribute(string role)
        {
            Role = role;
        }

        public string Role { get; }
    }
}
