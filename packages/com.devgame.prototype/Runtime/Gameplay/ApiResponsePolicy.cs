namespace DevGame.Prototype.Gameplay
{
    public static class ApiResponsePolicy
    {
        public static bool IsVerifiedRejection(long status, string code)
        {
            switch (status)
            {
                case 401: return code == "UNAUTHORIZED";
                case 404: return code == "SERVER_NOT_FOUND" || code == "CHARACTER_NOT_FOUND" || code == "ITEM_NOT_FOUND";
                case 409: return code == "LEASE_HELD" || code == "LEASE_STALE" || code == "LEASE_EXPIRED" ||
                    code == "VERSION_CONFLICT" || code == "CHECKPOINT_STALE" || code == "ITEM_NOT_GROUND" ||
                    code == "ITEM_NOT_OWNED" || code == "INVENTORY_FULL" || code == "IDEMPOTENCY_CONFLICT";
                case 413: return code == "BODY_TOO_LARGE";
                case 422: return code == "VALIDATION_ERROR";
                default: return false;
            }
        }

        public static bool IsRecoverableItemRejection(long status, string code) =>
            (status == 404 && code == "ITEM_NOT_FOUND") || (status == 409 &&
            (code == "VERSION_CONFLICT" || code == "ITEM_NOT_GROUND" || code == "ITEM_NOT_OWNED" || code == "INVENTORY_FULL"));

        public static bool IsUnknownMutation(string method, long status, string code, bool validSuccess,
            bool cancelled = false, bool responseComplete = true) =>
            method != "GET" && !validSuccess && (cancelled || !responseComplete || !IsVerifiedRejection(status, code));
    }
}
