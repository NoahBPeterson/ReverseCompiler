public static partial class rcsem {
    /// <summary>x of a call (rcsem.Sem._call; rcdec.Dec._call_args adds args, sig, nsig, sw).  target: address of the callee (None: through a pointer), argv: the values in the argument registers
    /// and the outgoing stack slots, wr: which instruction wrote a location last, rsp: the stack pointer at the call relative to the entry (None: unknown)</summary>
    public sealed class CallX {
        public long? target; public Dict<Val, V> argv = new(); public bool tail; public Dict<Val, long> wr = new(); public long? rsp;
        public rcdec.Sig? sig; public long? nsig;
        /// <summary>the arguments: [value V, kind "r" or "x", parsed type (Tup) or None]; element 0 is replaced in place</summary>
        public Lst<Lst<Val>>? args;
        /// <summary>number of an argument -> width of its store</summary>
        public Dict<long, long>? sw;
        public static implicit operator Val(CallX? x) => Val.Of(x);
    }
    /// <summary>x of a return: the values in the result registers, the call of a tail jump, val: the value returned (rcdec.Dec._returns)</summary>
    public sealed class RetX {
        public V? rax, xmm0, tail, val;
        public static implicit operator Val(RetX? x) => Val.Of(x);
    }
}
