namespace Leosac.KeyManager.Library.DivInput
{
    public class PaddingDivInputFragment : DivInputFragment
    {
        public PaddingDivInputFragment()
        {
            _padLength = 1;
        }

        public override string Name => "Padding";

        private int _padLength;
        public int PadLength
        {
            get => _padLength;
            set => SetProperty(ref _padLength, value);
        }

        private byte _padByte;
        public byte PadByte
        {
            get => _padByte;
            set => SetProperty(ref _padByte, value);
        }

        public override object Clone()
        {
            return new PaddingDivInputFragment
            {
                PadByte = PadByte,
                PadLength = PadLength
            };
        }

        public override string GetFragment(DivInputContext context)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(PadLength);
            int length = Convert.FromHexString(context.CurrentDivInput ?? string.Empty).Length;
            if (PadLength <= length)
            {
                return string.Empty;
            }

            var padding = new byte[PadLength - length];
            Array.Fill(padding, PadByte);
            return Convert.ToHexString(padding);
        }
    }
}
