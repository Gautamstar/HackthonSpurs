"""Exercise language negotiation on real public errors without changing workspace records."""
from concurrent.futures import ThreadPoolExecutor
import unittest

import test_document_api as fixtures
from workspace_client import call


class ProblemLanguages(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        """Start only a disposable API and database, then authenticate its synthetic administrator."""
        cls.addClassCleanup(fixtures.compose, "down", "-v", "--remove-orphans", "--rmi", "local")
        fixtures.compose("up", "--build", "-d", "--wait")
        fixtures.DocumentsAPI.ready()
        cls.base, cls.cookie = fixtures.DocumentsAPI.base, fixtures.DocumentsAPI.cookie

    def test_negotiation_and_parallel_isolation(self):
        """Check English defaults, weighted preferences and simultaneous anonymous auth challenges."""
        cases = [(None, "en"), ("fr-CA", "fr"), ("ES-mx", "es"), ("it, de", "en"),
                 ("fr;q=0.4, es;q=0.9", "es"), ("de, fr;q=0.7, es;q=0.7", "fr"),
                 ("en;q=0, fr;q=0, *;q=0.8", "es"), ("fr;q=0", "en"),
                 ("es-@garbage", "en"), ("fr;q=bogus", "en")]
        expected = {"en": "Sign in to access the workspace.", "es": "Inicia sesión para acceder al espacio de trabajo.",
                    "fr": "Connectez-vous pour accéder à l’espace de travail."}

        def probe(case):
            """Call the protected route concurrently with the language preference and expected locale in case."""
            preference, language = case
            headers = {"Accept-Language": preference} if preference else {}
            status, headers, body = call(self.base, "/api/auth/me", headers=headers)
            self.assertEqual((status, body["status"], body["code"]), (401, 401, "authentication_required"))
            self.assertEqual((headers["Content-Language"], body["title"]), (language, expected[language]))
            self.assertIn("accept-language", {field.strip().lower() for field in headers["Vary"].split(",")})

        with ThreadPoolExecutor(max_workers=6) as pool:
            list(pool.map(probe, cases * 2))

    def test_authenticated_and_original_data(self):
        """Change locale on one session; verify a localized 400 and invariant account attributes."""
        expected = {"en": "Invalid document ID.", "es": "El identificador del documento no es válido.",
                    "fr": "L’identifiant du document n’est pas valide."}
        users = []
        for language, title in expected.items():
            headers = {"Cookie": self.cookie, "Accept-Language": language}
            status, meta, problem = call(self.base, "/api/documents/not-a-uuid", headers=headers)
            self.assertEqual((status, problem["code"], problem["title"]), (400, "invalid_document_id", title))
            self.assertEqual(meta["Content-Language"], language)
            status, _, user = call(self.base, "/api/auth/me", headers=headers)
            self.assertEqual(status, 200)
            users.append(user)
        self.assertEqual(users, [users[0]] * 3)


if __name__ == "__main__":
    unittest.main()
