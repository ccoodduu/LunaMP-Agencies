namespace LmpCommon.Aboard
{
    public enum AboardPosture : byte
    {
        Seated = 0,

        /// <summary>
        /// Upright on a floor
        /// </summary>
        Walking = 1,

        /// <summary>
        /// Without gravity, turned any way
        /// </summary>
        Floating = 2
    }
}
