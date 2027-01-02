using System;
using System.Linq;

namespace System
{
    public static class TypeExtensions
    {
        public static bool IsSimpleType(this Type type)
        {
            if (type is null)
            {
                throw new ArgumentNullException(nameof(type));
            }

            return
        type.IsPrimitive
        || type.IsEnum
        || new Type[]
        {
            typeof(Enum),
            typeof(string),
            typeof(decimal),
            typeof(DateTime),
            typeof(DateTimeOffset),
            typeof(TimeSpan),
            typeof(Guid)
        }.Contains(type)
        || Type.GetTypeCode(type) != TypeCode.Object
        || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Nullable<>) && IsSimpleType(type.GetGenericArguments()[0]));
        }
    }
}
