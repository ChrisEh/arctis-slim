namespace ArctisSlim
{
    /// <summary>Something the user can change, whether it lives in the base station or in the DTS driver.</summary>
    public abstract class Adjustable
    {
        public readonly string Key; public readonly int Min, Max;
        protected Adjustable(string key, int min, int max) { Key = key; Min = min; Max = max; }
        public virtual bool Accepts(int v) { return v >= Min && v <= Max; }
        /// <summary>Applies the value and returns what is reported afterwards, or -1.</summary>
        public abstract int Write(int value);
    }
}
