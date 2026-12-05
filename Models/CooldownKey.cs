using System;

namespace RaidRepairCooldown.OpenMod.Models
{
    public enum CooldownTargetType : byte
    {
        Structure = 0,
        Barricade = 1,
        Vehicle = 2
    }

    public readonly struct CooldownKey : IEquatable<CooldownKey>
    {
        public CooldownTargetType TargetType { get; }
        public uint InstanceId { get; }

        public CooldownKey(CooldownTargetType targetType, uint instanceId)
        {
            TargetType = targetType;
            InstanceId = instanceId;
        }

        public bool Equals(CooldownKey other)
        {
            return TargetType == other.TargetType && InstanceId == other.InstanceId;
        }

        public override bool Equals(object? obj)
        {
            return obj is CooldownKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine((byte)TargetType, InstanceId);
        }
    }
}
