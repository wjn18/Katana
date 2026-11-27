using UnityEngine;
using UnityEngine.EventSystems;

namespace OCDesign.Samurai
{
    /// <summary>测试场开局选敌。每个按钮引用自己的敌人 Prefab，选择后才生成对手。</summary>
    [DisallowMultipleComponent]
    public sealed class SamuraiEnemyTestArena : MonoBehaviour
    {
        [SerializeField] private SamuraiPlayerInput playerInput;
        [SerializeField] private Transform enemySpawn;
        [SerializeField] private SamuraiHUDView hud;
        [SerializeField] private SamuraiSettingsUI settings;

        private void Awake()
        {
            playerInput.SuspendInput();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void BeginFight(SamuraiTrainingEnemy enemyPrefab)
        {
            if (!isActiveAndEnabled || enemyPrefab == null || playerInput.trainingEnemy != null) return;

            var enemy = Instantiate(enemyPrefab, enemySpawn.position, enemySpawn.rotation, enemySpawn);
            enemy.Configure(enemy.GetComponent<SamuraiCombatant>(), playerInput.actor, playerInput);
            playerInput.trainingEnemy = enemy;
            hud.enemy = enemy;
            settings.enemy = enemy;

            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            gameObject.SetActive(false);
            hud.gameObject.SetActive(true);
            playerInput.ResumeInput();
            playerInput.CaptureCursor();
        }
    }
}
