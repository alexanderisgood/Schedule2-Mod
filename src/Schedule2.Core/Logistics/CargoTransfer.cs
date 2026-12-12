using System;
using System.Reflection;

namespace Schedule2.Core.Logistics
{
    public static class CargoTransfer
    {
        // A native inventory event can throw after the slot has already changed.
        // Verify each side before recording progress. Zero means the order can wait.
        // A null result means the counts disagree and replaying the move is unsafe.
        public static int? Move(int count, Func<int> trunk, Func<int> trade, Action addCopy,
            Action<int> takeFromTrunk, Action<int> removeSurplus)
        {
            if (count < 1) return 0;
            int aboard = trunk();
            if (aboard < count) return 0;
            int before = trade();
            try { addCopy(); }
            catch (TargetInvocationException) when (trade() > before) { }
            int accepted = trade() - before;
            if (accepted < 0 || accepted > count || trunk() != aboard) return null;
            if (accepted == 0) return 0;

            try { takeFromTrunk(accepted); }
            catch (TargetInvocationException) { /* Check the physical count below. */ }
            int taken = aboard - trunk();
            if (taken < 0 || taken > accepted) return null;
            if (accepted > taken)
            {
                try { removeSurplus(accepted - taken); }
                catch (TargetInvocationException) { /* The rollback can also trigger an event. */ }
            }
            return trade() == before + taken && trunk() == aboard - taken ? taken : null;
        }
    }
}
