namespace HB.Abstracts
{
    public readonly struct HbInvocationResult
    {
        public HbInvocationResult(bool handled, object? value)
        {
            Handled = handled;
            Value = value;
        }

        public bool Handled { get; }

        public object? Value { get; }

        public static HbInvocationResult NotHandled => default;

        public static HbInvocationResult FromResult(object? value) => new HbInvocationResult(true, value);
    }
}
