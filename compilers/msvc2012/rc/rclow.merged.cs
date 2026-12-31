public static partial class rclow {
    public partial class Lift {
        /// <summary>Places of the frame (offset from the entry stack pointer) the code reads or writes through a register that holds their address, although the place itself could stand in the instruction.
        /// GoptCopyPropagation 1005aca0 (step 2, with GoptFindCopyValue 1005b2e0) puts the variable itself into every access through p while ONE copy `p = &x` is available on every way.  So the pointer had two sources:
        /// `c ? T(..) : T(..)` (or a reference bound to one of two objects).  Both objects have one place (StackPack), and FgTryTailMerge 100b6d60 may have joined the two `lea`; the bytes show one address.
        /// Not counted: the frame pointer, r11 (MdmGenEpilog 100af9f0 restores registers through it), an address with an index (an array), a pointer a loop steps</summary>
        public Lst<long> mergedplaces() {
            Lst<long> R = []; bool fp = Enumerable.Range(0, Math.Min(30, ins.Count)).Any(k => ins[k].mn == "lea" && ins[k].ops[0].reg == "rbp" && ins[k].ops[1].@base is "rsp" or "rax" or "r11");
            for (long k = 0; k < ins.Count; k++) {
                var x = ins[k]; if (!blk.Has(k) || x.mn is "lea" or "nop" || fr.Get(k) is not { } f) continue;
                foreach (var o in x.ops) if (o.k == "m" && o.@base is { } b && b is not ("rsp" or "rip" or "r11") && !(b == "rbp" && fp) && !Py.on(o.index) && f.TryGet(b, out long at) && at < 0 && at >= -fn.frame && !R.Contains(at)) R.Add(at);
            }
            return R;
        }
    }
}
