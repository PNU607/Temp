/// <summary>패널을 열지 않고 도둑의 목표 과자 제작을 시작하는 오븐.</summary>
public sealed class InteractableOven : ThiefInteractable
{
    public override bool TryInteract(NetworkPlayer player)
    {
        return player != null && player.TryStartCrafting(this);
    }
}
