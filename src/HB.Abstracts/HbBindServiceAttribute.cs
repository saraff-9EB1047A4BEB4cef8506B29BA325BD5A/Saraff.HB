using System;

namespace HB.Abstracts
{
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    public sealed class HbBindServiceAttribute : Attribute
    {
        public HbBindServiceAttribute(Type service, Type objectType)
        {
            Service = service;
            ObjectType = objectType;
        }

        public Type Service { get; }
        public Type ObjectType { get; }
    }
}
