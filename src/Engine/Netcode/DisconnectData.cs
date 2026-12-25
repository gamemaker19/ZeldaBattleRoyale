namespace Royale2D
{
    public class DisconnectData
    {
        // If null, clients won't proceed until it's set so they know the frame of DC and the final inputs of DC'ing player
        public Dictionary<int, FrameInput>? finalFrameInputs;
        public DcFrameInputAggregate finalFrameInputsAggregate = new DcFrameInputAggregate();
        // Set locally once finalFrameInputs was synced in the corresponding remote player's frameToInputs
        public bool finalFrameInputsProcessed;

        // -1 when no peer had any of their frames, i.e. a disconnect right at match start
        public int GetLastFinalFrame()
        {
            return finalFrameInputs == null || finalFrameInputs.Count == 0 ? -1 : finalFrameInputs.Keys.Max();
        }
    }

    public class DcFrameInputAggregate
    {
        public int totalInputCount = -1;
        public Dictionary<int, FrameInput> inputs = new Dictionary<int, FrameInput>();
        public bool complete => totalInputCount >= 0 && inputs.Count >= totalInputCount;

        public void Merge(Dictionary<int, FrameInput>? inputChunk, int totalInputCount)
        {
            if (this.totalInputCount != totalInputCount)
            {
                this.totalInputCount = totalInputCount;
                inputs.Clear();
            }

            if (inputChunk == null)
            {
                return;
            }

            foreach (KeyValuePair<int, FrameInput> entry in inputChunk)
            {
                inputs[entry.Key] = entry.Value;
            }
        }
    }
}
