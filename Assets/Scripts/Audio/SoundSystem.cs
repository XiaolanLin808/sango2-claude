using System.Collections;
using System.Collections.Generic;
using System.IO;
using Sango2.Boot;
using Sango2.Data;
using UnityEngine;
using UnityEngine.Networking;

namespace Sango2.Audio
{
    /// <summary>
    /// Sound effects come from the PAK's SOUND\*.WAV (decoded on first use and cached);
    /// music from the player's MP3 folder (01.mp3..17.mp3, the original CD tracks), streamed so a
    /// track never sits fully decoded in memory.
    /// </summary>
    public sealed class SoundSystem : MonoBehaviour
    {
        GameData _data;
        AudioSource _music;
        readonly List<AudioSource> _sfx = new List<AudioSource>();
        readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>(System.StringComparer.OrdinalIgnoreCase);
        int _track = -1;
        Coroutine _loading;

        public float MusicVolume = 0.8f, SfxVolume = 1f;

        /// <summary>Applies <see cref="MusicVolume"/> to the playing track.</summary>
        public void RefreshMusicVolume() { if (_music != null) _music.volume = MusicVolume; }

        void Awake()
        {
            _music = gameObject.AddComponent<AudioSource>();
            _music.loop = true;
            _music.playOnAwake = false;
            for (int i = 0; i < 8; i++)
            {
                var s = gameObject.AddComponent<AudioSource>();
                s.playOnAwake = false;
                _sfx.Add(s);
            }
        }

        public void Attach(GameData data) => _data = data;

        /// <summary>Plays SOUND\name.WAV (extension optional).</summary>
        public void Play(string name)
        {
            if (_data == null || string.IsNullOrEmpty(name)) return;
            if (!_clips.TryGetValue(name, out var clip))
            {
                string path = name.Replace('/', '\\');
                if (!path.StartsWith("SOUND\\", System.StringComparison.OrdinalIgnoreCase)) path = "SOUND\\" + path;
                if (!path.EndsWith(".WAV", System.StringComparison.OrdinalIgnoreCase)) path += ".WAV";
                var bytes = _data.Pak.Read(path);
                if (bytes != null)
                {
                    var pcm = Media.DecodeWav(bytes);
                    clip = AudioClip.Create(name, pcm.Samples.Length / pcm.Channels, pcm.Channels, pcm.Rate, false);
                    clip.SetData(pcm.Samples, 0);
                }
                _clips[name] = clip;
            }
            if (clip == null) return;
            foreach (var s in _sfx)
                if (!s.isPlaying) { s.PlayOneShot(clip, SfxVolume); return; }
            _sfx[0].PlayOneShot(clip, SfxVolume);
        }

        /// <summary>Plays CD track n (1-17) from the MP3 folder, looping. Silently does nothing without music files.</summary>
        public void PlayMusic(int track)
        {
            if (track == _track) return;
            _track = track;
            if (_loading != null) StopCoroutine(_loading);
            _music.Stop();
            if (_data?.Mp3Dir == null || track <= 0) return;
            var file = GameData.FindFile(_data.Mp3Dir, track.ToString("00") + ".mp3");
            if (file == null) return;
            _loading = StartCoroutine(LoadMusic(file));
        }

        public void StopMusic() { _track = -1; _music.Stop(); }

        IEnumerator LoadMusic(string file)
        {
            var uri = new System.Uri(Path.GetFullPath(file)).AbsoluteUri;
            using (var req = UnityWebRequestMultimedia.GetAudioClip(uri, AudioType.MPEG))
            {
                ((DownloadHandlerAudioClip)req.downloadHandler).streamAudio = true;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { Debug.LogWarning("Music load failed: " + req.error); yield break; }
                var clip = DownloadHandlerAudioClip.GetContent(req);
                var old = _music.clip;
                _music.clip = clip;
                _music.volume = MusicVolume;
                _music.Play();
                if (old != null && old != clip) Destroy(old);
            }
        }
    }
}
