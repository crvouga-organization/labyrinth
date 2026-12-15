"""No network, Vault session, real identifiers or secret values in these fixtures."""
import unittest
from unittest.mock import patch

import infra

UUID = "00000000-0000-4000-a000-000000000000"
IDENTITY = {"LABYRINTH_D1_ID": UUID, "LABYRINTH_ROOM": "test"}
DB = {"name": infra.DB, "uuid": UUID}


class Identity(unittest.TestCase):
    def test_only_the_labyrinth_apple_identity_is_forwarded(self):
        apple = {key: "fixture" for key in infra.github_env.APPLE}
        operator = {"CLOUDFLARE_ACCOUNT_ID": "account", "CLOUDFLARE_API_TOKEN": "token",
                    "APPLE_NOTARY_KEY_ID": "unrelated"}
        project = {**IDENTITY, **apple, "unrelated": "private"}
        with patch.object(infra, "vault", return_value=operator), \
                patch.object(infra, "resources", return_value=(project, False)), \
                patch.object(infra.sys, "argv", ["infra.py", "apply", "--sync"]), \
                patch.object(infra.github_env, "reconcile", return_value=False) as reconcile:
            infra.main()
            reconcile.assert_called_once_with({**operator, **IDENTITY, **apple}, apply=True, sync=True)

    def test_existing_room_is_never_replaced(self):
        with patch.object(infra, "vault", return_value=IDENTITY) as store, \
                patch.object(infra, "cloud", return_value=DB) as request:
            self.assertEqual(infra.resources({}, True), (IDENTITY, False))
            store.assert_called_once_with("get", infra.PROJECT)
            request.assert_called_once_with({}, "d1/database/" + UUID)
            for bad in [{}, {**DB, "name": "different"}, {**DB, "uuid": "another"}]:
                request.return_value = bad
                with self.assertRaisesRegex(RuntimeError, "disagree"):
                    infra.resources({}, True)
            self.assertTrue(all(call.args[0] == "get" for call in store.call_args_list))

    def test_missing_vault_identity_fails_closed_on_existing_cloud_resources(self):
        for databases, hosts in [([DB], []), ([], [{}]), (None, [])]:
            with patch.object(infra, "vault", return_value=None) as store, \
                    patch.object(infra, "cloud", side_effect=[databases, hosts]) as request:
                with self.assertRaisesRegex(RuntimeError, "Restore"):
                    infra.resources({}, True)
                store.assert_called_once()
                self.assertTrue(all(len(call.args) == 2 for call in request.call_args_list))

    def test_plan_then_initialize_then_noop(self):
        with patch.object(infra, "vault", side_effect=[None, None, None, IDENTITY, IDENTITY]) as store, \
                patch.object(infra.secrets, "token_hex", return_value="test"), \
                patch.object(infra, "cloud", side_effect=[[], [], [], [], DB, DB, DB]) as request:
            self.assertEqual(infra.resources({}, False), ({}, True))
            store.assert_called_once()
            self.assertEqual(infra.resources({}, True), (IDENTITY, True))
            self.assertEqual(infra.resources({}, True), (IDENTITY, False))
            self.assertEqual(sum(c.args[0] == "put" for c in store.call_args_list), 1)
            self.assertEqual(sum(len(c.args) == 3 for c in request.call_args_list), 1)


if __name__ == "__main__":
    unittest.main()
