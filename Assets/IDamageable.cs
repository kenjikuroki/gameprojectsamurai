public interface IDamageable
{
    bool IsGuarding { get; }
    void TakeDamage(int amount);
}
