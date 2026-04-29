/// <summary>
/// 攻撃を持つキャラクター共通インターフェース
/// </summary>
public interface IAttacker
{
    /// <summary>攻撃モーション全体</summary>
    bool IsAttacking { get; }

    /// <summary>当たり判定フレーム付近（この瞬間にガードアニメを出す）</summary>
    bool IsAtHitMoment { get; }

    /// <summary>パリィされた時に呼ばれる</summary>
    void OnParried();
}
