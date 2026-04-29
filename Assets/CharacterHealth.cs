using UnityEngine;

public class CharacterHealth : MonoBehaviour
{
    [SerializeField] private int maxHP = 1;
    private int hp;

    public bool IsDead => hp <= 0;

    void Awake() => hp = maxHP;

    public void TakeDamage(int amount)
    {
        if (IsDead) return;
        hp -= amount;
        if (hp <= 0) Die();
    }

    void Die()
    {
        Debug.Log($"★ {gameObject.name} 死亡！");
        gameObject.SetActive(false);
    }
}
