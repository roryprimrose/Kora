using Kora.Core;
using Kora.Core.Configuration;
using Kora.Core.Presentation;

namespace Kora.Application.Visuals;

/// <summary>
/// Owns the seeded presence swarm: each dot wanders through a unit ball in three dimensions and is projected
/// with its current depth, so it grows and brightens as it comes nearer and shrinks and fades as it recedes.
/// </summary>
public sealed class PresenceParticleField
{
    public static readonly TimeSpan QuietFrameInterval = TimeSpan.FromMilliseconds(198);

    // Keeps the farthest reachable dot at maximum dot size inside the drawing bounds at resting speech scale.
    private const double ProjectionScale = 0.38;
    private const double MinimumCruiseSpeed = 0.003;
    private const double CruiseSpeedRange = 0.003;
    private const double Steering = 0.12;
    private const double EdgeTurnStart = 0.9;
    private const double EdgeTurnStrength = 1;
    private const double FarthestPerspective = 0.72;
    private const double PerspectiveRange = 0.36;
    private const double FarthestRadiusFactor = 0.7;
    private const double RadiusFactorRange = 0.48;
    private readonly Particle[] particles;

    public PresenceParticleField()
    {
        var random = new Random(104729);
        particles = new Particle[PresenceSettings.GetParticleCount(PresenceSettings.MaximumDotDensityPercent)];
        for (var index = 0; index < particles.Length; index++)
        {
            var position = RandomDirection(random);
            var distance = Math.Cbrt(random.NextDouble());
            var heading = RandomDirection(random);
            particles[index] = new Particle(
                position.X * distance, position.Y * distance, position.Z * distance,
                heading.X, heading.Y, heading.Z,
                MinimumCruiseSpeed + random.NextDouble() * CruiseSpeedRange,
                0.7 + random.NextDouble() * 1.2,
                (uint)random.Next() | 1);
        }
    }

    public bool Advance(AssistantState state, TimeSpan elapsed, int density, int speed, bool reducedMotion)
    {
        PresenceSettings.ValidateDotDensityPercent(density);
        PresenceSettings.ValidateMovementSpeedPercent(speed);
        ArgumentOutOfRangeException.ThrowIfLessThan(elapsed, TimeSpan.Zero);
        var activity = GetActivity(state, speed, !reducedMotion);
        var remaining = Math.Min(elapsed.TotalMilliseconds, QuietFrameInterval.TotalMilliseconds);
        var count = PresenceSettings.GetParticleCount(density);
        while (activity > 0 && remaining > 0)
        {
            var step = Math.Min(remaining, PresenceAnimation.FrameInterval.TotalMilliseconds);
            Move(count, activity * step / PresenceAnimation.FrameInterval.TotalMilliseconds);
            remaining -= step;
        }
        return activity > 0 && elapsed > TimeSpan.Zero;
    }

    public static double GetActivity(AssistantState state, int speed, bool motionEnabled)
    {
        PresenceSettings.ValidateMovementSpeedPercent(speed);
        var activity = !motionEnabled ? 0 : state switch
        {
            AssistantState.Listening => 0.8,
            AssistantState.Calculating => 1.25,
            AssistantState.Waiting => 0.35,
            AssistantState.Executing => 1.5,
            AssistantState.Success => 0.08,
            AssistantState.Failure => 0.28,
            AssistantState.Information => 0.28,
            _ => 0,
        };
        return activity * speed / 100d;
    }

    private void Move(int count, double activity)
    {
        // Square-root scaling keeps the wandering path shape independent of speed and frame subdivision.
        var steering = Steering * Math.Sqrt(activity);
        for (var index = 0; index < count; index++)
        {
            var particle = particles[index];
            particle.HeadingX += particle.NextSteering() * steering;
            particle.HeadingY += particle.NextSteering() * steering;
            particle.HeadingZ += particle.NextSteering() * steering;
            var distance = Math.Sqrt(particle.X * particle.X + particle.Y * particle.Y + particle.Z * particle.Z);
            if (distance > EdgeTurnStart)
            {
                // Turning harder the farther a dot strays curves it back inside instead of bouncing it.
                var turn = EdgeTurnStrength * (distance - EdgeTurnStart) * activity / distance;
                particle.HeadingX -= particle.X * turn;
                particle.HeadingY -= particle.Y * turn;
                particle.HeadingZ -= particle.Z * turn;
            }
            var length = Math.Sqrt(particle.HeadingX * particle.HeadingX + particle.HeadingY * particle.HeadingY
                + particle.HeadingZ * particle.HeadingZ);
            particle.HeadingX /= length;
            particle.HeadingY /= length;
            particle.HeadingZ /= length;
            var travel = particle.Speed * activity;
            particle.X += particle.HeadingX * travel;
            particle.Y += particle.HeadingY * travel;
            particle.Z += particle.HeadingZ * travel;
        }
    }

    public int Project(Span<PresenceParticle> destination, int density, int dotSize, double width, double height, double speechScale)
    {
        PresenceSettings.ValidateDotDensityPercent(density);
        PresenceSettings.ValidateDotSizePercent(dotSize);
        var count = PresenceSettings.GetParticleCount(density);
        if (destination.Length < count)
        {
            throw new ArgumentException("The destination cannot hold the selected particles.", nameof(destination));
        }
        if (!double.IsFinite(width) || width <= 0 || !double.IsFinite(height) || height <= 0
            || !double.IsFinite(speechScale) || speechScale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Projection dimensions and scale must be positive and finite.");
        }
        var scale = Math.Min(width, height) * ProjectionScale * speechScale;
        // Density selects the seeded prefix. Every dot shares one colour, so draw order cannot change the
        // composited result and no per-frame depth sort is needed.
        for (var index = 0; index < count; index++)
        {
            var particle = particles[index];
            var nearness = (particle.Z + 1) / 2;
            var perspective = FarthestPerspective + nearness * PerspectiveRange;
            destination[index] = new PresenceParticle(
                width / 2 + particle.X * scale * perspective, height / 2 + particle.Y * scale * perspective,
                particle.Size * dotSize / 100d * (FarthestRadiusFactor + nearness * RadiusFactorRange),
                Math.Clamp((int)Math.Round(nearness * PresenceParticle.MaximumDepth), 0, PresenceParticle.MaximumDepth));
        }
        return count;
    }

    private static (double X, double Y, double Z) RandomDirection(Random random)
    {
        var z = random.NextDouble() * 2 - 1;
        var angle = random.NextDouble() * Math.Tau;
        var radius = Math.Sqrt(1 - z * z);
        return (radius * Math.Cos(angle), radius * Math.Sin(angle), z);
    }

    private sealed class Particle(
        double x, double y, double z, double headingX, double headingY, double headingZ,
        double speed, double size, uint steeringState)
    {
        public double X = x;
        public double Y = y;
        public double Z = z;
        public double HeadingX = headingX;
        public double HeadingY = headingY;
        public double HeadingZ = headingZ;
        public readonly double Speed = speed;
        public readonly double Size = size;
        private uint steeringState = steeringState;

        // A per-dot xorshift stream keeps steering deterministic without sharing or allocating a random source.
        public double NextSteering()
        {
            steeringState ^= steeringState << 13;
            steeringState ^= steeringState >> 17;
            steeringState ^= steeringState << 5;
            return steeringState / 2147483648d - 1;
        }
    }
}