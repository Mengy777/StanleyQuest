using UnityEngine;

namespace OfficeQuest
{
    // Prototype captions at the corresponding source-map trigger volumes.
    public sealed class MapStoryCue : MonoBehaviour
    {
        [SerializeField] private string cue;
        private bool played;

        public void Configure(string id) => cue = id;

        private void OnTriggerEnter(Collider other)
        {
            if (played || other.GetComponentInParent<CharacterController>() == null) return;
            var player = FindFirstObjectByType<OfficeBootstrap>();
            if (player == null) return;
            played = true;
            switch (cue)
            {
                case "office_intro":
                    player.ShowStorySubtitle("Стэнли работал в кабинете 427.");
                    player.ShowStorySubtitle("Каждый день он выполнял задания на компьютере.");
                    break;
                case "office_missing_orders":
                    player.ShowStorySubtitle("Сегодня привычные указания так и не появились.");
                    break;
            }
        }
    }
}
