using UnityEngine;

namespace PianoMR
{
    /// <summary>
    /// Particles for the notes (a SongTheme's noteParticles prefab): when a key goes down, a gold flash and a
    /// spray of sparks where its bar starts; while the key is held, a column of twinkling sparkles and blue smoke
    /// wisps rising from there, which carries on drifting up after the key is released.
    ///
    /// All notes share the three particle systems below and this script emits into them (ParticleSystem.Emit), so
    /// ten held notes cost the same draw calls as one. Their own Emission modules stay off; their other modules
    /// (noise, colour and size over lifetime, trails) shape how the particles move and fade. NoteBarVisualizer puts
    /// one instance under the bar stream and calls NoteOn / NoteOff with positions in this transform's space.
    /// </summary>
    public class NoteParticles : MonoBehaviour
    {
        [Header("Systems (world space, emission off)")]
        public ParticleSystem glow;
        public ParticleSystem sparkles;
        public ParticleSystem wisps;

        [Header("Key press")]
        public Color pressColor = new Color(1f, 0.72f, 0.35f);
        [Tooltip("Size of the flash where the bar starts (meters).")]
        public float pressGlowSize = 0.09f;
        public int pressSparks = 16;
        public float pressSparkSpeed = 0.45f;

        [Header("While held (per second, for an average strike)")]
        public float sparkleRate = 70f;
        public float wispRate = 3f;
        public float heldGlowRate = 12f;
        [Tooltip("Size of the glow that stays where the bar starts while the key is held (meters).")]
        public float heldGlowSize = 0.045f;

        [Header("Sparkles")]
        public Vector2 riseSpeed = new Vector2(0.18f, 0.45f);
        public Vector2 sparkleLifetime = new Vector2(1.4f, 2.6f);
        public Vector2 sparkleSize = new Vector2(0.0025f, 0.008f);
        public Color sparkleColor = new Color(0.82f, 0.88f, 1f);
        public Color goldColor = new Color(1f, 0.78f, 0.45f);
        [Range(0f, 1f)] public float goldShare = 0.2f;

        [Header("Smoke wisps")]
        public Color wispColor = new Color(0.32f, 0.42f, 1f, 0.3f);
        public Vector2 wispRiseSpeed = new Vector2(0.12f, 0.3f);
        public Vector2 wispLifetime = new Vector2(1.8f, 2.8f);
        public Vector2 wispSize = new Vector2(0.006f, 0.015f);

        [Header("Along the bars")]
        [Tooltip("Held-note sparkles start anywhere along this much of the bar behind its key (m), not only at the key.")]
        public float spawnLength = 0.015f;
        [Tooltip("Sparkles also drift this fast along the bar stream (m/s, + = away from the keys), so they travel " +
                 "with the bars instead of staying behind at the keys.")]
        public float streamDrift = 0f;

        [Header("Strike")]
        [Tooltip("How much harder strikes give more and bigger particles (0 = every strike the same).")]
        [Range(0f, 1f)] public float velocityInfluence = 0.6f;

        struct Held
        {
            public bool on;
            public Vector3 local;
            public float width, strength;
            public float sparkleDue, wispDue, glowDue;
        }

        readonly Held[] _held = new Held[128];

        void Awake()
        {
            foreach (var ps in new[] { glow, sparkles, wisps })
            {
                if (ps == null) continue;
                var emission = ps.emission;
                emission.enabled = false;
                ps.Play();
            }
        }

        /// <summary>localPos: where the bar starts, in this transform's space; keyWidth in meters; velocity 0..1.</summary>
        public void NoteOn(int note, Vector3 localPos, float keyWidth, float velocity)
        {
            if (note < 0 || note >= _held.Length) return;
            float strength = Mathf.Lerp(1f, 0.4f + 1.2f * velocity, velocityInfluence);
            _held[note] = new Held { on = true, local = localPos, width = keyWidth, strength = strength };

            Vector3 origin = transform.TransformPoint(localPos);
            if (glow != null)
                glow.Emit(new ParticleSystem.EmitParams
                {
                    position = origin, velocity = Vector3.zero, applyShapeToPosition = false,
                    startSize = pressGlowSize * (0.6f + 0.4f * strength), startLifetime = 0.45f, startColor = pressColor,
                }, 1);

            if (sparkles != null)
            {
                int count = Mathf.RoundToInt(pressSparks * strength);
                for (int i = 0; i < count; i++)
                {
                    var dir = new Vector3(Random.Range(-0.6f, 0.6f), Random.Range(0.5f, 1f), Random.Range(-0.3f, 0.6f));
                    sparkles.Emit(new ParticleSystem.EmitParams
                    {
                        position = origin, applyShapeToPosition = false,
                        velocity = transform.TransformDirection(dir.normalized * pressSparkSpeed * Random.Range(0.4f, 1f) * strength
                                                                + new Vector3(0f, 0f, streamDrift)),
                        startSize = Random.Range(sparkleSize.x, sparkleSize.y),
                        startLifetime = Random.Range(0.5f, 1.1f),
                        startColor = Random.value < 0.5f ? goldColor : pressColor,
                    }, 1);
                }
            }
        }

        public void NoteOff(int note)
        {
            if (note >= 0 && note < _held.Length) _held[note].on = false;
        }

        public void ReleaseAll()
        {
            for (int i = 0; i < _held.Length; i++) _held[i].on = false;
        }

        void Update() => Advance(Time.deltaTime);

        /// <summary>Emits the held notes' particles for dt seconds (Update does; editor previews call it themselves).</summary>
        public void Advance(float dt)
        {
            for (int n = 0; n < _held.Length; n++)
            {
                if (!_held[n].on) continue;
                ref Held h = ref _held[n];

                h.sparkleDue += sparkleRate * h.strength * dt;
                for (; h.sparkleDue >= 1f && sparkles != null; h.sparkleDue -= 1f)
                    sparkles.Emit(new ParticleSystem.EmitParams
                    {
                        position = Origin(h), applyShapeToPosition = false,
                        velocity = Rise(riseSpeed, 0.05f),
                        startSize = Random.Range(sparkleSize.x, sparkleSize.y) * Mathf.Sqrt(h.strength),
                        startLifetime = Random.Range(sparkleLifetime.x, sparkleLifetime.y),
                        startColor = Random.value < goldShare ? goldColor : sparkleColor,
                    }, 1);

                h.wispDue += wispRate * h.strength * dt;
                for (; h.wispDue >= 1f && wisps != null; h.wispDue -= 1f)
                    wisps.Emit(new ParticleSystem.EmitParams
                    {
                        position = Origin(h), applyShapeToPosition = false,
                        velocity = Rise(wispRiseSpeed, 0.08f),
                        startSize = Random.Range(wispSize.x, wispSize.y),
                        startLifetime = Random.Range(wispLifetime.x, wispLifetime.y),
                        startColor = wispColor,
                    }, 1);

                h.glowDue += heldGlowRate * dt;
                for (; h.glowDue >= 1f && glow != null; h.glowDue -= 1f)
                    glow.Emit(new ParticleSystem.EmitParams
                    {
                        position = transform.TransformPoint(h.local), velocity = Vector3.zero, applyShapeToPosition = false,
                        startSize = heldGlowSize * Random.Range(0.85f, 1.15f), startLifetime = 0.35f,
                        startColor = pressColor * new Color(1f, 1f, 1f, 0.6f),
                    }, 1);

                // a note held while the app stalls shouldn't dump a pile of particles in one frame
                h.sparkleDue = Mathf.Min(h.sparkleDue, 4f);
                h.wispDue = Mathf.Min(h.wispDue, 2f);
                h.glowDue = Mathf.Min(h.glowDue, 2f);
            }
        }

        /// <summary>A random point across the key's width, just past where the bar starts.</summary>
        Vector3 Origin(in Held h)
        {
            return transform.TransformPoint(h.local + new Vector3(Random.Range(-0.4f, 0.4f) * h.width, 0.002f,
                                                                  Random.Range(0f, Mathf.Max(spawnLength, 0.001f))));
        }

        Vector3 Rise(Vector2 speed, float sideways)
        {
            var v = new Vector3(Random.Range(-sideways, sideways), Random.Range(speed.x, speed.y),
                                Random.Range(-sideways, sideways) + streamDrift);
            return transform.TransformDirection(v);
        }
    }
}
