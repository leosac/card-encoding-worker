using Leosac.CredentialProvisioning.Core.Contexts;

namespace Leosac.CredentialProvisioning.Encoding.LLA.Chip
{
    public abstract class LLAAction<T, C> : EncodingAction<T> where T : Leosac.CredentialProvisioning.Encoding.EncodingActionProperties, new() where C : LibLogicalAccess.Chip
    {
        protected LLAAction(T properties) : base(properties)
        {

        }

        public override void Run(CredentialContext<EncodingFragmentTemplateContent> encodingCtx, CardContext cardCtx)
        {
            var llaCtx = cardCtx as LLACardContext;
            if (llaCtx == null)
            {
                throw new EncodingException("Device context must be of type LLA");
            }

            var chip = llaCtx.Chip as C;
            if (chip == null)
            {
                throw new EncodingException("Wrong chip type");
            }

            if (encodingCtx is not EncodingContext encCtx)
            {
                throw new EncodingException("Encoding context must be of type EncodingContext");
            }

            Run(chip, encCtx, llaCtx);
        }

        public abstract void Run(C chip, EncodingContext encodingCtx, LLACardContext cardCtx);
    }
}
