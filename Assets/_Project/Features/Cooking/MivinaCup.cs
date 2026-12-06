using Dormitory7.Interaction;
using UnityEngine;

namespace Dormitory7.Features.Cooking
{
    public class MivinaCup : MonoBehaviour, IInteractable
    {
        [SerializeField] private GameObject noodlesVisual;

        public bool HasNoodles { get; private set; }

        private void Awake()
        {
            if (noodlesVisual != null)
                noodlesVisual.SetActive(false);
        }

        public string GetPrompt(PlayerContext context)
        {
            if (HasNoodles)
                return "Залізна чашка з «Мівіною» — залийте окропом з електрочайника";
            return CanInteract(context)
                ? "[E] Покласти «Мівіну» в залізну чашку"
                : "Залізна чашка — візьміть пачку «Мівіни» в руку";
        }

        public bool CanInteract(PlayerContext context) =>
            !HasNoodles && context.Inventory != null && context.Inventory.HasActiveItemWithId("mivina");

        public void Interact(PlayerContext context)
        {
            if (!CanInteract(context) || !context.Inventory.TryConsumeActiveItem()) return;
            HasNoodles = true;
            if (noodlesVisual != null)
                noodlesVisual.SetActive(true);
        }

        public void ClearNoodles()
        {
            HasNoodles = false;
            if (noodlesVisual != null)
                noodlesVisual.SetActive(false);
        }
    }
}
