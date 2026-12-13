using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace CutsceneFramework
{
    public enum MusicAction { Play, CrossFade, Volume, Stop, Restore }

    public sealed class MusicCue
    {
        public float time, duration;
        public MusicAction action;
        public SongDef song;
        public float volume = 1f;
        public bool loop;

        internal bool StartsSong => action == MusicAction.Play || action == MusicAction.CrossFade;
        internal bool Valid => float.IsFinite(time + duration) && time >= 0 && duration >= 0 &&
            volume >= 0 && volume <= 1 && (!StartsSong || song != null);
    }

    internal sealed class CutsceneMusic : IDisposable
    {
        private sealed class Voice
        {
            public AudioSource source;
            public float songVolume, from, to, start, duration;
            public bool retiring;

            public float At(float t) => duration == 0 ? to : Mathf.Lerp(from, to, (t - start) / duration);

            public void Fade(float time, float seconds, float target, bool retire = false)
            {
                from = At(time);
                start = time;
                duration = seconds;
                to = target;
                retiring = retire;
            }

            public void Destroy()
            {
                if (source == null) return;
                source.Stop();
                UnityEngine.Object.Destroy(source.gameObject);
            }
        }

        private readonly MusicCue[] cues;
        private readonly List<Voice> voices = new();
        private int next;
        public bool Override { get; private set; }

        public CutsceneMusic(List<MusicCue> track)
        {
            if (track.Any(c => c?.Valid != true || (c.StartsSong && c.song.clip == null)))
                throw new ArgumentException("Invalid music cue or missing SongDef clip.");
            cues = track.OrderBy(c => c.time).ToArray();
        }

        public void Update(float time)
        {
            while (next < cues.Length && cues[next].time <= time)
            {
                MusicCue c = cues[next++];
                Override = c.action != MusicAction.Restore;
                foreach (var v in voices)
                {
                    if (c.action == MusicAction.Volume)
                    {
                        if (!v.retiring) v.Fade(c.time, c.duration, c.volume);
                    }
                    else
                    {
                        float fade = c.action == MusicAction.Stop || c.action == MusicAction.CrossFade ? c.duration : 0;
                        v.Fade(c.time, fade, 0, true);
                    }
                }
                if (!c.StartsSong) continue;
                var go = new GameObject("CutsceneMusic");
                go.transform.parent = Find.Root.soundRoot.sourcePool.sourcePoolCamera.cameraSourcesContainer.transform;
                var voice = new Voice { source = go.AddComponent<AudioSource>(), songVolume = c.song.volume };
                voices.Add(voice);
                voice.Fade(c.time, c.duration, c.volume);
                AudioSource source = voice.source;
                source.bypassEffects = source.bypassListenerEffects = source.bypassReverbZones = true;
                source.priority = 0;
                source.spatialBlend = 0;
                source.loop = c.loop;
                source.clip = c.song.clip;
                source.volume = Mathf.Clamp01(voice.At(time) * voice.songVolume * Prefs.VolumeMusic);
                source.Play();
            }
            for (int i = voices.Count - 1; i >= 0; i--)
            {
                Voice v = voices[i];
                if (v.retiring && time >= v.start + v.duration)
                {
                    v.Destroy();
                    voices.RemoveAt(i);
                }
                else v.source.volume = Mathf.Clamp01(v.At(time) * v.songVolume * Prefs.VolumeMusic);
            }
        }

        public void Dispose()
        {
            Override = false;
            foreach (var voice in voices) voice.Destroy();
            voices.Clear();
        }
    }
}
