
module main (
	A,
	I1,
	I3,
	I4,
	I5,
	Y);

input bit A;
input bit I1;
input bit I3;
input bit I4;
input bit I5;
output bit Y;
wire G1;
wire G2;
wire G3;
wire G4;
wire G5;
wire G6;

assign G1 = A ^ I1;
assign G2 = ~ G1;
assign G3 = G2 & I3;
assign G5 = G3 | I5;
assign G4 = G3 | I4;
assign G6 = G4 | G5;
assign Y = G6;



endmodule
