using System;
using Dormitory7.Core;
using Dormitory7.Data;
using Dormitory7.Interaction;
using Dormitory7.UI;
using UnityEngine;

namespace Dormitory7.Features.Cooking
{
    public class MivinaKettleStation : MonoBehaviour, IInteractable
    {
        public static event Action OnAnyMivinaBrewed;

        private const float BoilSeconds = 5f;
        private const float HotSeconds = 10f;

        [SerializeField] private BalanceConfig balanceConfig;
        [SerializeField] private MivinaCup cup;
        [SerializeField] private ParticleSystem steam;

        private float _boilRemaining;
        private float _hotRemaining;

        public bool IsHot => _hotRemaining > 0f;

        private void Update()
        {
            if (GameStateManager.Instance != null && GameStateManager.Instance.CurrentState != GameState.Playing)
                return;

            if (_boilRemaining > 0f)
            {
                _boilRemaining = Mathf.Max(0f, _boilRemaining - Time.deltaTime);
                if (_boilRemaining == 0f)
                {
                    _hotRemaining = HotSeconds;
                    if (steam != null)
                        steam.Play();
                }
            }
            else if (IsHot)
            {
                _hotRemaining = Mathf.Max(0f, _hotRemaining - Time.deltaTime);
                if (!IsHot)
                    StopSteam();
            }

            if (steam != null && steam.isPaused)
                steam.Play();
        }

        private void LateUpdate()
        {
            if (steam != null && steam.isPlaying && GameStateManager.Instance != null &&
                GameStateManager.Instance.CurrentState != GameState.Playing)
                steam.Pause();
        }

        private void StopSteam()
        {
            if (steam != null)
                steam.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        public string GetPrompt(PlayerContext context)
        {
            if (_boilRemaining > 0f)
                return $"Електрочайник кип’ятить воду ({Mathf.CeilToInt(_boilRemaining)} с)";
            if (!IsHot)
                return "[E] Увімкнути електрочайник (5 с)";
            int seconds = Mathf.CeilToInt(_hotRemaining);
            return cup != null && cup.HasNoodles
                ? $"[E] Залити «Мівіну» окропом ({seconds} с)"
                : $"Електрочайник: вода гаряча ще {seconds} с. Покладіть «Мівіну» в залізну чашку";
        }

        public bool CanInteract(PlayerContext context) =>
            cup != null && _boilRemaining <= 0f && (!IsHot || cup.HasNoodles);

        public void Interact(PlayerContext context)
        {
            if (!CanInteract(context)) return;

            if (!IsHot)
            {
                _boilRemaining = BoilSeconds;
                return;
            }

            cup.ClearNoodles();
            _hotRemaining = 0f;
            StopSteam();
            float restore = balanceConfig != null ? balanceConfig.mivinaEnergyRestore : 25f;
            context.Stats?.ModifyEnergy(restore);
            OnAnyMivinaBrewed?.Invoke();
            HudController.Instance?.ShowToast($"Заварено «Мівіну»! (+{Mathf.RoundToInt(restore)}% Енергії)");
        }
    }
}
