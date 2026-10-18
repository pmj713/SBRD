using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using MRD.Battle;
using MRD.Data;

namespace MRD.Game
{
    /// <summary>
    /// 배경음과 스킬 효과음을 튼다.
    /// - 배경음: 평소엔 전투 음악, 카메라가 레이드 장소를 보고 있으면 레이드 음악으로 천천히 바뀐다 (둘 다 반복).
    /// - 액티브 스킬: 4신수 전용 이펙트(SkillData.activeVisual)에 맞는 소리를, 이펙트가 터지는 순간(시전 동작이 내려치는 순간)에 맞춰 튼다.
    /// - 발동형 스킬: 기절/방어력 감소/둔화/고정 피해마다 짧은 소리. 평타마다 자주 터지므로 같은 소리는 짧은 간격 안에 겹쳐 틀지 않는다.
    /// 음량은 설정창(SettingsUI)에서 바꿀 수 있고 PlayerPrefs에 저장된다.
    /// </summary>
    public class GameAudio : MonoBehaviour
    {
        private const int SfxVoices = 10;              // 동시에 낼 수 있는 효과음 수
        private const float SameClipInterval = 0.09f;  // 같은 소리를 이 간격 안에 또 틀지 않는다
        private const float BgmFadeSpeed = 0.6f;       // 초당 음량 변화 (배경음 교체)
        /// <summary>액티브 스킬음 최대 길이 (초). 쿨타임(3초)과 같게 해서, 다음 시전 소리가 나기 전에 확실히 끝나도록 이 뒤로는 줄여 끊는다.</summary>
        public const float ActiveSfxMaxSeconds = 3f;
        /// <summary>발동형(평타 중 확률) 스킬음 최대 길이 (초). 자주 터지므로 짧게 끊는다.</summary>
        public const float TriggerSfxMaxSeconds = 1f;
        private const float CutFadeSeconds = 0.25f;

        private AudioLibrary _library;
        private CombatManager _combat;
        private GameManager _game;
        private Func<BattleUnit, float> _impactDelay;
        private Func<bool> _isRaidView;

        private AudioSource _battleSource, _raidSource;
        private readonly List<AudioSource> _voices = new List<AudioSource>();
        private readonly Dictionary<AudioClip, float> _lastPlayed = new Dictionary<AudioClip, float>();
        private readonly Dictionary<AudioSource, Coroutine> _cuts = new Dictionary<AudioSource, Coroutine>();
        private int _nextVoice;
        private float _bgmVolume, _sfxVolume;

        private const string BgmVolumeKey = "MRD.BgmVolume";
        private const string SfxVolumeKey = "MRD.SfxVolume";

        /// <summary>배경음 음량 (0~1). 바꾸면 저장된다.</summary>
        public float BgmVolume
        {
            get => _bgmVolume;
            set { _bgmVolume = Mathf.Clamp01(value); PlayerPrefs.SetFloat(BgmVolumeKey, _bgmVolume); }
        }

        /// <summary>효과음 음량 (0~1). 바꾸면 저장된다.</summary>
        public float SfxVolume
        {
            get => _sfxVolume;
            set { _sfxVolume = Mathf.Clamp01(value); PlayerPrefs.SetFloat(SfxVolumeKey, _sfxVolume); }
        }

        /// <summary>테스트용: 지금까지 튼 효과음 수.</summary>
        public int PlayedSfxCount { get; private set; }

        public void Initialize(AudioLibrary library, CombatManager combat, GameManager game,
            Func<BattleUnit, float> impactDelay, Func<bool> isRaidView)
        {
            _library = library;
            _combat = combat;
            _game = game;
            _impactDelay = impactDelay;
            _isRaidView = isRaidView;
            if (_library == null) return;

            _bgmVolume = PlayerPrefs.GetFloat(BgmVolumeKey, _library.bgmVolume);
            _sfxVolume = PlayerPrefs.GetFloat(SfxVolumeKey, _library.sfxVolume);
            _battleSource = CreateSource("BattleBgm", _library.battleBgm, loop: true);
            _raidSource = CreateSource("RaidBgm", _library.raidBgm, loop: true);
            _battleSource.volume = _bgmVolume;
            _raidSource.volume = 0f;
            if (Application.isPlaying)
            {
                if (_battleSource.clip != null) _battleSource.Play();
                if (_raidSource.clip != null) _raidSource.Play();
            }
            for (int i = 0; i < SfxVoices; i++) _voices.Add(CreateSource("Sfx" + i, null, loop: false));

            if (_combat != null) _combat.OnSkillEffect += HandleSkillEffect;
        }

        private void OnDestroy()
        {
            if (_combat != null) _combat.OnSkillEffect -= HandleSkillEffect;
        }

        private AudioSource CreateSource(string name, AudioClip clip, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = loop;
            source.playOnAwake = false;
            source.spatialBlend = 0f; // 위에서 내려다보는 게임이라 화면 어디서든 같은 크기로 들린다
            return source;
        }

        private void Update()
        {
            if (_library == null || _battleSource == null) return;
            bool raid = _isRaidView != null && _isRaidView() && _library.raidBgm != null;
            // 바꾸는 속도는 음량과 상관없이 일정하게 (설정창에서 음량을 바꾸면 바로 따라간다).
            float step = Mathf.Max(BgmFadeSpeed * _bgmVolume, 1.5f) * Time.unscaledDeltaTime;
            _battleSource.volume = Mathf.MoveTowards(_battleSource.volume, raid ? 0f : _bgmVolume, step);
            _raidSource.volume = Mathf.MoveTowards(_raidSource.volume, raid ? _bgmVolume : 0f, step);
        }

        /// <summary>지금 크게 들리는 배경음 (테스트·디버그용).</summary>
        public AudioClip AudibleBgm => _battleSource == null ? null
            : _raidSource.volume > _battleSource.volume ? _raidSource.clip : _battleSource.clip;

        public void HandleSkillEffect(SkillEffectEvent e)
        {
            if (_library == null || e.Skill == null) return;
            var (clip, volume, pitch) = ClipFor(e);
            if (clip == null) return;
            float delay = e.IsActive && _impactDelay != null && e.Caster != null ? _impactDelay(e.Caster) : 0f;
            float maxSeconds = e.IsActive ? ActiveSfxMaxSeconds : TriggerSfxMaxSeconds;
            if (delay > 0f && Application.isPlaying) StartCoroutine(PlayLater(delay, clip, volume, pitch, maxSeconds));
            else Play(clip, volume, pitch, maxSeconds);
        }

        /// <summary>스킬 발동에 맞는 소리, 음량(0~1, 효과음 음량에 곱함), 음높이.</summary>
        public (AudioClip clip, float volume, float pitch) ClipFor(SkillEffectEvent e)
        {
            if (e.IsActive)
            {
                switch (e.Skill.activeVisual)
                {
                    case SkillVisual.Firestorm: return (_library.fireStorm, 1f, 1f);
                    case SkillVisual.ThunderStrike: return (_library.thunderStrike, 1f, 1f);
                    case SkillVisual.IceField: return (_library.iceField, 1f, 1f);
                    case SkillVisual.EarthCrack: return (_library.earthCrack, 1f, 1f);
                }
            }
            // 발동형(평타 중 확률) 스킬과 전용 소리가 없는 액티브 스킬은 효과 종류별 짧은 소리.
            float scale = e.IsActive ? 0.9f : 0.55f;
            switch (e.Type)
            {
                case TriggerEffectType.Stun: return (_library.stunHit, scale, 1f);
                case TriggerEffectType.ArmorShred: return (_library.armorBreak, scale, 1f);
                case TriggerEffectType.Slow: return (_library.iceField, scale * 0.5f, 1.25f); // 얼음 소리를 짧고 가볍게
                default: return (_library.magicHit, scale, 1f);
            }
        }

        private IEnumerator PlayLater(float delay, AudioClip clip, float volume, float pitch, float maxSeconds)
        {
            yield return new WaitForSeconds(delay);
            Play(clip, volume, pitch, maxSeconds);
        }

        /// <summary>
        /// 효과음 한 번. 같은 소리는 아주 짧은 간격 안에 다시 틀지 않고, 목소리가 모자라면 가장 오래된 것을 끊는다.
        /// maxSeconds가 0보다 크면 그 시간에 맞춰 짧게 줄여 끊는다 (원본이 길어도 짧고 굵게).
        /// </summary>
        public bool Play(AudioClip clip, float volume, float pitch, float maxSeconds = 0f)
        {
            if (clip == null || _library == null || _voices.Count == 0) return false;
            float now = Time.unscaledTime;
            if (_lastPlayed.TryGetValue(clip, out float last) && now - last < SameClipInterval && Application.isPlaying) return false;
            _lastPlayed[clip] = now;

            AudioSource voice = null;
            for (int i = 0; i < _voices.Count; i++)
            {
                var candidate = _voices[(_nextVoice + i) % _voices.Count];
                if (!candidate.isPlaying) { voice = candidate; break; }
            }
            if (voice == null) voice = _voices[_nextVoice % _voices.Count];
            _nextVoice = (_nextVoice + 1) % _voices.Count;

            if (_cuts.TryGetValue(voice, out var running) && running != null) StopCoroutine(running);
            _cuts.Remove(voice);
            voice.clip = clip;
            voice.volume = Mathf.Clamp01(volume) * _sfxVolume;
            voice.pitch = pitch * UnityEngine.Random.Range(0.96f, 1.04f); // 같은 소리가 반복돼도 덜 기계적으로
            if (Application.isPlaying)
            {
                voice.Play();
                if (maxSeconds > 0f && clip.length / Mathf.Max(0.1f, voice.pitch) > maxSeconds)
                    _cuts[voice] = StartCoroutine(CutAfter(voice, maxSeconds));
            }
            PlayedSfxCount++;
            return true;
        }

        // maxSeconds 직전부터 빠르게 줄여서 뚝 끊기지 않게 멈춘다.
        private IEnumerator CutAfter(AudioSource voice, float maxSeconds)
        {
            yield return new WaitForSeconds(Mathf.Max(0f, maxSeconds - CutFadeSeconds));
            float start = voice.volume;
            for (float t = 0f; t < CutFadeSeconds; t += Time.deltaTime)
            {
                voice.volume = Mathf.Lerp(start, 0f, t / CutFadeSeconds);
                yield return null;
            }
            voice.Stop();
            _cuts.Remove(voice);
        }
    }
}
