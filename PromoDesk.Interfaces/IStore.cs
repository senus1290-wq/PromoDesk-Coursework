using System;
using PromoDesk.Domain;

namespace PromoDesk.Interfaces
{
    public interface IStore
    {
        Snapshot Read();
        void Write(Action<IWork> change);
    }
    public interface IWork
    {
        Snapshot Data { get; }
        void AddCampaign(Campaign campaign);
        void AddClaim(Claim claim);
        void UpdateClaim(Claim claim, Step previous);
        void AddMovement(Movement movement);
    }
}
