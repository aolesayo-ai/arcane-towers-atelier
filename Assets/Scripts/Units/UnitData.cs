using UnityEngine;

public enum TargetType
{
    GroundOnly,
    AirAndGround,
    BuildingsOnly
}

public enum UnitType
{
    Ground,
    Air
}

[CreateAssetMenu(fileName = "NewUnitData", menuName = "ArcaneTowers/Unit Data")]
public class UnitData : ScriptableObject
{
    public string unitName;
    public Sprite icon;
    public GameObject prefab;

    public int manaCost = 3;
    public float maxHealth = 100f;
    public float damage = 15f;
    public float attackRange = 1.5f;
    public float moveSpeed = 2.0f;

    public UnitType unitType = UnitType.Ground;
    public TargetType targetType = TargetType.GroundOnly;
}