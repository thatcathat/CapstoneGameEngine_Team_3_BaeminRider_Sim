namespace DeliveryRider
{
    // Sounds played as a cinematic's own time passes them, in order of time. The ids are in GameAudioSettings
    // (Tools/Delivery Rider/Audio/Assign Cinematic Sounds); the moments were tried out in Tools/IncidentViewer.
    internal sealed class CinematicSounds
    {
        private readonly (float at, string id)[] cues;
        private int next;

        // All of them together, on top of each sound's own volume.
        public float Volume { get; set; } = 1f;

        public CinematicSounds(params (float at, string id)[] cues) => this.cues = cues;

        public void Play(float time)
        {
            for (; next < cues.Length && time >= cues[next].at; next++) AudioManager.Instance?.PlaySFX(cues[next].id, gain: Volume);
        }

        // After a skip, in black: what still sounds ends, and what was skipped stays silent.
        public void Skip(float to = float.PositiveInfinity)
        {
            while (next < cues.Length && cues[next].at < to) next++;
            AudioManager.Instance?.StopSFX();
        }
    }
}
