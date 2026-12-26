// Turns v by a quaternion. A matrix as uniform would leave garbage on the heap in every frame: C# hands it over in a box.
vec3 turned(vec4 q, vec3 v) { return v + 2. * cross(q.xyz, cross(q.xyz, v) + q.w * v); }
