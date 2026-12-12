using SeamlessIVA.Core;
using UnityEngine;

namespace SeamlessIVA
{
    /// <summary>Door sounds from KSP's own clips (nothing shipped): a latch click as the door unlatches and seats,
    /// the servo whirr while it swings.</summary>
    class DoorSounds
    {
        const string LatchClip = "Squad/Sounds/sound_click_latch";
        const string MotorClip = "Squad/Sounds/sound_servomotor";
        readonly AudioSource latch, motor;

        public DoorSounds(GameObject host)
        {
            latch = Make(host, LatchClip, false);
            motor = Make(host, MotorClip, true);
        }

        static AudioSource Make(GameObject host, string clipName, bool loop)
        {
            var clip = GameDatabase.Instance.GetAudioClip(clipName);
            if (clip == null)
            {
                Log.Warn("sound not found: " + clipName);
                return null;
            }
            var s = host.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = loop;
            s.playOnAwake = false;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = 1.5f;
            s.maxDistance = 40f;
            s.dopplerLevel = 0f;
            return s;
        }

        float Volume => GameSettings.SHIP_VOLUME * Settings.SoundVolume;

        public void Play(DoorEvent e)
        {
            switch (e)
            {
                case DoorEvent.StartedOpening:
                    Click(1f);
                    Motor(true, 1.1f);
                    break;
                case DoorEvent.StartedClosing:
                    Motor(true, 0.95f);
                    break;
                case DoorEvent.FinishedOpening:
                    Motor(false, 1f);
                    break;
                case DoorEvent.FinishedClosing:
                    Motor(false, 1f);
                    Click(0.8f);
                    break;
            }
        }

        void Click(float pitch)
        {
            if (latch == null) return;
            latch.pitch = pitch;
            latch.PlayOneShot(latch.clip, Volume);
        }

        void Motor(bool on, float pitch)
        {
            if (motor == null) return;
            if (on)
            {
                motor.pitch = pitch;
                motor.volume = Volume * 0.6f;
                if (!motor.isPlaying) motor.Play();
            }
            else
            {
                motor.Stop();
            }
        }
    }
}
