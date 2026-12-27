public static partial class rcpe {
    /// <summary>the unwind record of a function (rcpe.Image.unwind)</summary>
    public sealed record Unwind {
        public long flags, prolog, codes, frame_reg, begin, end;
        public long? handler_rva, lsda_rva;
    }
}
