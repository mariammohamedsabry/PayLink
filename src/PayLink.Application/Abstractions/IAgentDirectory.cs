namespace PayLink.Application.Abstractions;

public interface IAgentDirectory
{
    // The wallet of the agent, or null when the user does not exist or is not an agent.
    Task<long?> GetAgentWalletIdAsync(long agentUserId, CancellationToken cancellationToken);
}
