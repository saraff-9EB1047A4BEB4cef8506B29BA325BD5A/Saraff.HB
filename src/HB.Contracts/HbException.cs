using System;

namespace HB.Contracts
{
    public class HbException : Exception
    {
        public HbException() { }
        public HbException(string message) : base(message) { }
        public HbException(string message, Exception innerException) : base(message, innerException) { }
    }
}
